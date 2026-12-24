import { Injectable, inject } from '@angular/core';
import { Title, Meta } from '@angular/platform-browser';
import { DOCUMENT } from '@angular/common';
import { TranslationService } from './translation.service';

type SeoLangCopy = {
  baseTitle: string;
  defaultDescription: string;
  defaultKeywords: string;
};

@Injectable({
  providedIn: 'root'
})
export class SeoService {
  private titleService = inject(Title);
  private metaService = inject(Meta);
  private document = inject(DOCUMENT);
  private translation = inject(TranslationService);
  private readonly seoCopy: Record<string, SeoLangCopy> = {
    en: {
      baseTitle: 'Goals247 - Football News 24/7, Live Scores & Transfers',
      defaultDescription: 'Goals247 brings football news 24/7, live scores, fixtures, standings and the latest transfer updates.',
      defaultKeywords: 'football news, live scores, fixtures, standings, transfers, football 24/7',
    },
    vi: {
      baseTitle: 'Goals247 - Tin tức bóng đá 24/7, Kết quả & Chuyển nhượng',
      defaultDescription: 'Goals247 - Tin tức bóng đá 24/7, tỷ số trực tiếp, lịch thi đấu, bảng xếp hạng và chuyển nhượng mới nhất.',
      defaultKeywords: 'tin bong da, bong da 24/7, ty so truc tiep, ket qua bong da, lich thi dau, chuyen nhuong, bang xep hang',
    },
    zh: {
      baseTitle: 'Goals247 - 24/7 足球新闻、比分与转会',
      defaultDescription: 'Goals247 提供 24/7 足球新闻、即时比分、赛程、积分榜和最新转会动态。',
      defaultKeywords: '足球新闻, 即时比分, 赛程, 积分榜, 转会, 24/7 足球',
    },
    th: {
      baseTitle: 'Goals247 - ข่าวฟุตบอล 24/7, สกอร์สดและตลาดนักเตะ',
      defaultDescription: 'Goals247 รวบรวมข่าวฟุตบอล 24/7, ไลฟ์สกอร์, โปรแกรมแข่ง, ตารางคะแนน และข่าวย้ายนักเตะล่าสุด',
      defaultKeywords: 'ข่าวฟุตบอล, ไลฟ์สกอร์, โปรแกรมแข่ง, ตารางคะแนน, ข่าวย้ายทีม, ฟุตบอล 24/7',
    },
  };

  public setMetaTags(config: {
    title: string;
    description: string;
    keywords?: string;
    imageUrl?: string;
    urlPath: string;
  }) {
    const lang = this.translation.currentLang();
    const seoCopy = this.getSeoCopy(lang);
    const baseTitle = seoCopy.baseTitle;
    const description = config.description || seoCopy.defaultDescription;
    const keywords = config.keywords || seoCopy.defaultKeywords;
    const fullTitle = config.title ? `${config.title} | ${baseTitle}` : baseTitle;
    
    // Set document title
    this.titleService.setTitle(fullTitle);

    // Standard meta tags
    this.metaService.updateTag({ name: 'description', content: description });
    this.metaService.updateTag({ name: 'keywords', content: keywords });
    this.metaService.updateTag({ property: 'og:locale', content: this.getOgLocale(lang) });

    // Get origin dynamically safely
    // NOTE: fallback is the production domain; in browser we prefer document.location.origin.
    let origin = 'https://goals247.net';
    try {
      if (this.document?.location?.origin) {
        origin = this.document.location.origin;
      }
    } catch {
      // Server-side fallback or security sandbox
    }

    // Router URL is "internal" (without /:lang) because we use LocaleLocationStrategy.
    // Build SEO URLs using the *external* URL (with /:lang prefix).
    const internalPath = this.normalizeInternalPath(config.urlPath);
    this.metaService.updateTag({ name: 'robots', content: this.getRobotsDirective(internalPath) });
    const canonicalPath = this.buildLangPath(this.translation.currentLang(), internalPath);
    const canonicalUrl = `${origin}${canonicalPath}`;
    const imageUrl = this.toAbsoluteUrl(
      config.imageUrl || '/assets/images/goals247-ball.svg',
      origin,
    );

    // Open Graph (Facebook, Zalo, Telegram, etc.)
    this.metaService.updateTag({ property: 'og:title', content: fullTitle });
    this.metaService.updateTag({ property: 'og:description', content: description });
    this.metaService.updateTag({ property: 'og:url', content: canonicalUrl });
    this.metaService.updateTag({ property: 'og:type', content: 'website' });
    this.metaService.updateTag({ property: 'og:image', content: imageUrl });

    // Twitter Card
    this.metaService.updateTag({ name: 'twitter:card', content: 'summary_large_image' });
    this.metaService.updateTag({ name: 'twitter:title', content: fullTitle });
    this.metaService.updateTag({ name: 'twitter:description', content: description });
    this.metaService.updateTag({ name: 'twitter:image', content: imageUrl });

    // Canonical & Hreflang headers
    this.updateLinkHeaders(origin, internalPath);
  }

  private normalizeInternalPath(path: string): string {
    const raw = (path || '').trim();
    if (!raw) return '/';

    // remove hash fragment for canonical/hreflang; keep query stripping later
    const noHash = raw.split('#')[0];
    const normalized = noHash.startsWith('/') ? noHash : `/${noHash}`;
    return normalized;
  }

  private buildLangPath(lang: string, internalPath: string): string {
    const cleanPath = internalPath.split('?')[0]; // Strip query parameters for canonical/hreflang
    if (cleanPath === '/' || cleanPath === '') return `/${lang}`;
    return `/${lang}${cleanPath}`;
  }

  private toAbsoluteUrl(url: string, origin: string): string {
    if (!url) return `${origin}/assets/images/goals247-ball.svg`;
    if (/^https?:\/\//i.test(url)) return url;
    if (url.startsWith('//')) {
      try {
        const protocol = new URL(origin).protocol || 'https:';
        return `${protocol}${url}`;
      } catch {
        return `https:${url}`;
      }
    }

    const normalizedPath = url.startsWith('/') ? url : `/${url}`;
    return `${origin}${normalizedPath}`;
  }

  private getRobotsDirective(internalPath: string): string {
    const path = (internalPath || '').split('?')[0];
    if (path.startsWith('/auth') || path.startsWith('/account')) {
      return 'noindex, nofollow';
    }
    return 'index, follow';
  }

  private getSeoCopy(lang: string): SeoLangCopy {
    return this.seoCopy[lang] || this.seoCopy['en'];
  }

  private getOgLocale(lang: string): string {
    const locales: Record<string, string> = {
      en: 'en_US',
      vi: 'vi_VN',
      zh: 'zh_CN',
      th: 'th_TH',
    };
    return locales[lang] || locales['en'];
  }

  private updateLinkHeaders(origin: string, internalPath: string) {
    // 1. Update Canonical Link
    const canonicalPath = this.buildLangPath(this.translation.currentLang(), internalPath);
    const absoluteCanonicalUrl = `${origin}${canonicalPath}`;
    
    let canonical = this.document.getElementById('canonical-link') as HTMLLinkElement;
    if (!canonical) {
      canonical = this.document.createElement('link');
      canonical.id = 'canonical-link';
      canonical.setAttribute('rel', 'canonical');
      this.document.head.appendChild(canonical);
    }
    canonical.setAttribute('href', absoluteCanonicalUrl);

    // 2. Multilingual Hreflang Links (en, vi, zh, th)
    const languages = ['en', 'vi', 'zh', 'th'];

    languages.forEach((lang) => {
      let hreflangLink = this.document.getElementById(`hreflang-${lang}`) as HTMLLinkElement;
      if (!hreflangLink) {
        hreflangLink = this.document.createElement('link');
        hreflangLink.id = `hreflang-${lang}`;
        hreflangLink.setAttribute('rel', 'alternate');
        hreflangLink.setAttribute('hreflang', lang);
        this.document.head.appendChild(hreflangLink);
      }
      const href = `${origin}${this.buildLangPath(lang, internalPath)}`;
      hreflangLink.setAttribute('href', href);
    });

    // x-default hreflang (default to English version)
    let defaultHreflang = this.document.getElementById('hreflang-default') as HTMLLinkElement;
    if (!defaultHreflang) {
      defaultHreflang = this.document.createElement('link');
      defaultHreflang.id = 'hreflang-default';
      defaultHreflang.setAttribute('rel', 'alternate');
      defaultHreflang.setAttribute('hreflang', 'x-default');
      this.document.head.appendChild(defaultHreflang);
    }
    defaultHreflang.setAttribute('href', `${origin}${this.buildLangPath('en', internalPath)}`);
  }

  public setStructuredData(data: object) {
    // Remove any existing JSON-LD script we added (by id)
    const existingScript = this.document.getElementById('json-ld');
    if (existingScript) {
      existingScript.remove();
    }

    const script = this.document.createElement('script');
    script.id = 'json-ld';
    script.type = 'application/ld+json';
    script.textContent = JSON.stringify(data);
    this.document.head.appendChild(script);
  }
}
