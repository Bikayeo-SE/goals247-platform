import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink, Router } from '@angular/router';
import { Subject } from 'rxjs';
import { takeUntil } from 'rxjs/operators';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { DOCUMENT } from '@angular/common';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { NewsApiService, NewsArticle, NewsContentBlock } from '../../services/news-api.service';
import { SeoService } from '../../services/seo.service';

@Component({
  selector: 'app-news-detail',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './news-detail.html'
})
export class NewsDetailComponent implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  private newsApi = inject(NewsApiService);
  private sanitizer = inject(DomSanitizer);
  private seo = inject(SeoService);
  private router = inject(Router);
  private document = inject(DOCUMENT);
  private destroy$ = new Subject<void>();

  private getBaseUrl(): string {
    let origin = 'https://goals247.net';
    try {
      if (this.document?.location?.origin) {
        origin = this.document.location.origin;
      }
    } catch {
      // Server-side fallback or security sandbox
    }
    return origin;
  }

  public loading = signal<boolean>(true);
  public error = signal<string | null>(null);
  public article = signal<NewsArticle | null>(null);
  public dedupedImages = computed(() => {
    const a = this.article();
    if (!a) return [];

    const cover = a.imageUrl || '';
    const list = Array.isArray(a.contentImages) ? a.contentImages : [];

    const seen = new Set<string>();
    const out: string[] = [];

    const normalize = (s: string) =>
      (s || '')
        .trim()
        .replace(/^https?:\/\//i, '')
        .replace(/^\/\//, '')
        .replace(/\?.*$/, '')
        .replace(/#.*$/, '')
        .toLowerCase();

    const coverKey = normalize(cover);
    if (coverKey) seen.add(coverKey);

    for (const img of list) {
      const key = normalize(img);
      if (!key) continue;
      if (seen.has(key)) continue;
      seen.add(key);
      out.push(img);
    }

    return out;
  });
  public paragraphs = computed(() => {
    const a = this.article();
    const text = a?.contentText ?? '';
    if (!text) return [];
    return text
      .split(/\n{2,}/g)
      .map(s => s.trim())
      .filter(Boolean);
  });

  public blocks = computed<NewsContentBlock[]>(() => {
    const a = this.article();
    if (!a) return [];

    const clean = (s: string) => (s || '').trim().replace(/^`|`$/g, '').replace(/"$/g, '').replace(/^'|'$/g, '');

    const fromApi = Array.isArray(a.contentBlocks) ? a.contentBlocks : [];
    const normalized = fromApi
      .map(b => ({
        type: (b?.type || 'p').toLowerCase(),
        text: clean(b?.text || ''),
        url: clean(b?.url || ''),
        caption: clean(b?.caption || '')
      }))
      .filter(b => (['img', 'iframe', 'video'].includes(b.type) ? !!b.url : !!b.text));

    if (normalized.length > 0) return normalized;

    // Fallback: use ContentText + ContentImages (order is lost but the UI is not empty).
    const out: NewsContentBlock[] = [];
    for (const p of this.paragraphs()) {
      out.push({ type: 'p', text: p, url: '', caption: '' });
    }
    for (const img of this.dedupedImages()) {
      out.push({ type: 'img', text: '', url: clean(img), caption: '' });
    }
    return out;
  });

  ngOnInit() {
    this.route.paramMap.pipe(takeUntil(this.destroy$)).subscribe(params => {
      const id = params.get('id');
      if (!id) return;
      this.fetch(id);
    });
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();
  }

  private fetch(id: string) {
    this.loading.set(true);
    this.error.set(null);
    this.article.set(null);

    this.newsApi.getById(id).subscribe({
      next: (data) => {
        this.article.set(data);
        this.loading.set(false);
        if (data) {
          this.seo.setMetaTags({
            title: data.title,
            description: data.excerpt || data.contentText?.substring(0, 150) || '',
            imageUrl: data.imageUrl ? this.imageSrc(data.id) : undefined,
            urlPath: this.router.url
          });
          
          // Set Article structured data
          const articleSchema: Record<string, unknown> = {
            "@context": "https://schema.org",
            "@type": "NewsArticle",
            headline: data.title,
            description: data.excerpt || data.contentText?.substring(0, 150) || '',
            image: data.imageUrl ? [`${this.getBaseUrl()}${this.imageSrc(data.id)}`] : undefined,
            datePublished: data.publishedAt,
            dateModified: data.updatedAt,
            author: {
              "@type": "Organization",
              name: "Goals 24/7"
            },
            publisher: {
              "@type": "Organization",
              name: "Goals 24/7",
              logo: {
                "@type": "ImageObject",
                url: `${this.getBaseUrl()}/favicon.ico`
              }
            }
          };
          
          // Remove undefined values
          Object.keys(articleSchema).forEach(key => {
            if (articleSchema[key] === undefined) {
              delete articleSchema[key];
            }
          });
          
          this.seo.setStructuredData(articleSchema);
        }
      },
      error: () => {
        this.error.set('News is not ready');
        this.loading.set(false);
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

  public contentImageSrc(url: string): string {
    return `/api/v1/news/image-proxy?url=${encodeURIComponent(url)}`;
  }

  public safeIframeUrl(url: string): SafeResourceUrl {
    return this.sanitizer.bypassSecurityTrustResourceUrl(url);
  }
}
