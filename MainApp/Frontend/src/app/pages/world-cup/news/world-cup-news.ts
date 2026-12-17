import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, effect, inject, signal } from '@angular/core';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { RouterLink } from '@angular/router';
import { NewsApiService, NewsArticle } from '../../../services/news-api.service';
import { TranslationService } from '../../../services/translation.service';

@Component({
  selector: 'app-world-cup-news',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './world-cup-news.html'
})
export class WorldCupNewsComponent implements OnInit {
  public wc = inject(WorldCupContextService);
  private newsApi = inject(NewsApiService);
  private translation = inject(TranslationService);
  private seo = inject(SeoService);

  public loading = signal<boolean>(false);
  public loadingMore = signal<boolean>(false);
  public error = signal<string | null>(null);
  private readonly articlesSignal = signal<NewsArticle[]>([]);
  private readonly nextCursorSignal = signal<string | null>(null);

  public items = computed(() => this.articlesSignal());
  public hasMore = computed(() => !!this.nextCursorSignal());

  constructor() {
    effect(
      () => {
        this.translation.currentLang();
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.fetchInitial();
      }
    );
  }

  ngOnInit() {
    this.seo.setMetaTags({
      title: 'World Cup 2026 News - Latest Football Updates',
      description: 'Read the latest World Cup 2026 news and updates. Follow team news, player transfers, injuries and match previews.',
      keywords: 'World Cup news, football news, World Cup 2026, sports news, team updates, international football',
      urlPath: '/world-cup/news'
    });

    this.fetchInitial();
  }

  private fetchInitial() {
    this.loading.set(true);
    this.error.set(null);

    this.newsApi.getNews({ limit: 30, tag: 'worldcup' }).subscribe({
      next: (data) => {
        this.articlesSignal.set(data.items ?? []);
        this.nextCursorSignal.set(data.nextCursor ?? null);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Failed to load news');
        this.articlesSignal.set([]);
        this.nextCursorSignal.set(null);
        this.loading.set(false);
      }
    });
  }

  public loadMore() {
    if (this.loadingMore() || !this.nextCursorSignal()) return;

    this.loadingMore.set(true);
    this.error.set(null);

    this.newsApi.getNews({ limit: 30, before: this.nextCursorSignal()!, tag: 'worldcup' }).subscribe({
      next: (data) => {
        const current = this.articlesSignal();
        const incoming = data.items ?? [];
        this.articlesSignal.set([...current, ...incoming]);
        this.nextCursorSignal.set(data.nextCursor ?? null);
        this.loadingMore.set(false);
      },
      error: () => {
        this.loadingMore.set(false);
      }
    });
  }

  public formatTime(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleString(undefined, { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  }

  public imageSrc(id: string): string {
    return `/api/v1/news/${encodeURIComponent(id)}/image`;
  }
}
