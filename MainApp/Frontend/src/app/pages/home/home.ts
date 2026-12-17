import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { NewsApiService, NewsArticle } from '../../services/news-api.service';
import { TranslationService } from '../../services/translation.service';
import { UserPreferencesService } from '../../services/user-preferences.service';
import { SeoService } from '../../services/seo.service';
import { Router } from '@angular/router';
import { MatchService } from '../../services/match';
import { Match } from '../../models/match.model';

@Component({
  selector: 'app-home',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './home.html'
})
export class HomeComponent implements OnInit {
  private newsApi = inject(NewsApiService);
  private translation = inject(TranslationService);
  private prefs = inject(UserPreferencesService);
  private seo = inject(SeoService);
  private router = inject(Router);
  private matchService = inject(MatchService);

  public loading = signal<boolean>(false);
  public loadingMore = signal<boolean>(false);
  public loadingTags = signal<boolean>(false);
  public loadingMatches = computed(() => this.matchService.next24hLoading());
  public error = signal<string | null>(null);
  public now = signal<number>(Date.now());

  private readonly articlesSignal = signal<NewsArticle[]>([]);
  private readonly nextCursorSignal = signal<string | null>(null);
  private readonly selectedTagSignal = signal<string | null>(null);
  private readonly tagsSignal = signal<string[]>([]);

  public hero = computed(() => this.articlesSignal()[0] ?? null);
  public list = computed(() => this.articlesSignal().slice(1));
  public hasMore = computed(() => !!this.nextCursorSignal());
  public selectedTag = computed(() => this.selectedTagSignal());
  public tags = computed(() => this.tagsSignal());
  public followedTeamIds = computed(() => this.prefs.state().followedTeamIds);

  constructor() {
    // Update current time every second for countdown
    if (typeof window !== 'undefined') {
      setInterval(() => {
        this.now.set(Date.now());
      }, 1000);
    }

    effect(() => {
      // Re-fetch when language changes
      this.translation.currentLang();
      this.fetchTags();
      this.fetchInitial();

      // Update SEO tags reactively
      const title = this.translation.translate('home.matchday.title');
      const description = this.translation.translate('home.matchday.desc');
      this.seo.setMetaTags({
        title,
        description,
        urlPath: this.router.url
      });

      this.seo.setStructuredData([
        {
          "@context": "https://schema.org",
          "@type": "WebSite",
          name: "Goals247",
          url: `https://goals247.net/${this.translation.currentLang()}`,
          inLanguage: this.translation.currentLang(),
          description
        },
        {
          "@context": "https://schema.org",
          "@type": "CollectionPage",
          name: title,
          url: `https://goals247.net/${this.translation.currentLang()}`,
          inLanguage: this.translation.currentLang(),
          description
        }
      ]);
    });
  }

  ngOnInit() {
    const saved = this.prefs.state().newsTag ?? null;
    if (saved) this.selectedTagSignal.set(saved);
    this.fetchUpcomingMatches();
  }

  public retry() {
    this.fetchInitial();
  }

  private fetchInitial() {
    this.loading.set(true);
    this.error.set(null);
    this.articlesSignal.set([]);
    this.nextCursorSignal.set(null);

    this.newsApi.getNews({ limit: 30, tag: this.selectedTagSignal() ?? undefined }).subscribe({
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
    if (this.loadingMore() || !this.nextCursorSignal()) return;

    this.loadingMore.set(true);
    this.error.set(null);

    this.newsApi.getNews({ limit: 30, before: this.nextCursorSignal()!, tag: this.selectedTagSignal() ?? undefined }).subscribe({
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

  public selectTag(tag: string | null) {
    if (this.selectedTagSignal() === tag) return;
    this.selectedTagSignal.set(tag);
    this.prefs.setNewsTag(tag);
    this.fetchInitial();
  }

  private fetchTags() {
    this.loadingTags.set(true);
    this.newsApi.getTopTags(18).subscribe({
      next: (data) => {
        this.tagsSignal.set(data.items ?? []);
        this.loadingTags.set(false);
      },
      error: () => {
        this.tagsSignal.set([]);
        this.loadingTags.set(false);
      }
    });
  }

  public formatTime(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleString(undefined, { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  }

  public formatMatchTime(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleString(undefined, { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  }

  public getCountdown(matchDate: string): string {
    const diff = new Date(matchDate).getTime() - this.now();
    if (diff <= 0) return '00:00';
    const totalSeconds = Math.floor(diff / 1000);
    const h = Math.floor(totalSeconds / 3600);
    const m = Math.floor((totalSeconds % 3600) / 60);
    if (h > 0) {
      return `${h.toString().padStart(2, '0')}:${m.toString().padStart(2, '0')}`;
    }
    const s = totalSeconds % 60;
    return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  }

  public imageSrc(id: string): string {
    return `/api/v1/news/${encodeURIComponent(id)}/image`;
  }

  public upcomingMatches = computed(() => this.matchService.next24hMatches());
  
  private fetchUpcomingMatches() {
    this.matchService.fetchNext24hMatches();
  }
}
