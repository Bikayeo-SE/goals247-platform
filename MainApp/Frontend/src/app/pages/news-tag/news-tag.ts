import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject } from 'rxjs';
import { takeUntil } from 'rxjs/operators';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { NewsApiService, NewsArticle } from '../../services/news-api.service';
import { TranslationService } from '../../services/translation.service';
import { UserPreferencesService } from '../../services/user-preferences.service';

@Component({
  selector: 'app-news-tag',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './news-tag.html'
})
export class NewsTagComponent implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  private newsApi = inject(NewsApiService);
  private translation = inject(TranslationService);
  private prefs = inject(UserPreferencesService);
  private destroy$ = new Subject<void>();

  public tag = signal<string>('');
  public loading = signal<boolean>(false);
  public loadingMore = signal<boolean>(false);
  public error = signal<string | null>(null);

  private readonly articlesSignal = signal<NewsArticle[]>([]);
  private readonly nextCursorSignal = signal<string | null>(null);

  public items = computed(() => this.articlesSignal());
  public hasMore = computed(() => !!this.nextCursorSignal());

  constructor() {
    effect(() => {
      // Re-fetch when language or route tag changes
      this.translation.currentLang();
      const tag = this.tag().trim();
      if (!tag) return;
      this.fetchInitial();
    });
  }

  ngOnInit() {
    this.route.paramMap.pipe(takeUntil(this.destroy$)).subscribe(params => {
      const t = params.get('tag') ?? '';
      this.tag.set(t);
      this.prefs.setNewsTag(t || null);
    });
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }

  public retry() {
    this.fetchInitial();
  }

  private fetchInitial() {
    const tag = this.tag().trim();
    if (!tag) return;

    this.loading.set(true);
    this.error.set(null);
    this.articlesSignal.set([]);
    this.nextCursorSignal.set(null);

    this.newsApi.getNews({ limit: 30, tag }).subscribe({
      next: (data) => {
        this.articlesSignal.set(data.items ?? []);
        this.nextCursorSignal.set(data.nextCursor ?? null);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Failed to load news');
        this.loading.set(false);
      }
    });
  }

  public loadMore() {
    const tag = this.tag().trim();
    if (!tag) return;
    if (this.loadingMore() || !this.nextCursorSignal()) return;

    this.loadingMore.set(true);
    this.error.set(null);

    this.newsApi.getNews({ limit: 30, before: this.nextCursorSignal()!, tag }).subscribe({
      next: (data) => {
        const current = this.articlesSignal();
        const incoming = data.items ?? [];
        this.articlesSignal.set([...current, ...incoming]);
        this.nextCursorSignal.set(data.nextCursor ?? null);
        this.loadingMore.set(false);
      },
      error: () => {
        this.error.set('Failed to load news');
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

