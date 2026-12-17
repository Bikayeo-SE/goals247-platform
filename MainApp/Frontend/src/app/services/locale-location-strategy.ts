import { Injectable, Inject, PLATFORM_ID, Optional, Injector } from '@angular/core';
import { PathLocationStrategy, PlatformLocation, APP_BASE_HREF } from '@angular/common';
import { isPlatformBrowser } from '@angular/common';
import { TranslationService, Language } from './translation.service';

const SUPPORTED_LANGS: Language[] = ['en', 'vi', 'zh', 'th'];

@Injectable({
  providedIn: 'root'
})
export class LocaleLocationStrategy extends PathLocationStrategy {
  private translationService!: TranslationService;

  constructor(
    platformLocation: PlatformLocation,
    @Optional() @Inject(APP_BASE_HREF) baseHref: string,
    private injector: Injector,
    @Inject(PLATFORM_ID) private platformId: Object
  ) {
    super(platformLocation, baseHref);
  }

  private getTranslationService(): TranslationService {
    if (!this.translationService) {
      this.translationService = this.injector.get(TranslationService);
    }
    return this.translationService;
  }

  private getLangFromPath(path: string): { lang: Language | null, strippedPath: string } {
    const cleanPath = path.startsWith('/') ? path : '/' + path;
    const parts = cleanPath.split('/');
    const firstPart = parts[1] as Language;
    if (SUPPORTED_LANGS.includes(firstPart)) {
      const stripped = '/' + parts.slice(2).join('/');
      return { lang: firstPart, strippedPath: stripped };
    }
    return { lang: null, strippedPath: cleanPath };
  }

  override path(includeHash?: boolean): string {
    const rawPath = super.path(includeHash);
    const { lang, strippedPath } = this.getLangFromPath(rawPath);
    
    if (isPlatformBrowser(this.platformId)) {
      if (lang) {
        // Sync language to translation service if different
        const tService = this.getTranslationService();
        if (tService.currentLang() !== lang) {
          // Temporarily disable popstate updates to avoid routing loops
          tService.setLanguage(lang, false);
        }
        return strippedPath;
      } else {
        // No language prefix. Get active language from translation service
        const tService = this.getTranslationService();
        const currentLang = tService.currentLang();
        
        // Rewrite URL in browser history
        const newUrl = '/' + currentLang + (rawPath === '/' ? '' : rawPath);
        window.history.replaceState(window.history.state, '', newUrl);
        
        return rawPath;
      }
    }
    
    return lang ? strippedPath : rawPath;
  }

  override prepareExternalUrl(internal: string): string {
    const tService = this.getTranslationService();
    const lang = tService.currentLang();
    const prefix = '/' + lang;
    const formattedInternal = internal.startsWith('/') ? internal : '/' + internal;
    
    if (formattedInternal.startsWith(prefix + '/') || formattedInternal === prefix) {
      return super.prepareExternalUrl(formattedInternal);
    }
    
    const external = prefix + (formattedInternal === '/' ? '' : formattedInternal);
    return super.prepareExternalUrl(external);
  }

  override pushState(state: any, title: string, url: string, queryParams: string): void {
    const tService = this.getTranslationService();
    const lang = tService.currentLang();
    const prefix = '/' + lang;
    const formattedUrl = url.startsWith('/') ? url : '/' + url;
    
    let externalUrl = formattedUrl;
    if (!formattedUrl.startsWith(prefix + '/') && formattedUrl !== prefix) {
      externalUrl = prefix + (formattedUrl === '/' ? '' : formattedUrl);
    }
    
    super.pushState(state, title, externalUrl, queryParams);
  }

  override replaceState(state: any, title: string, url: string, queryParams: string): void {
    const tService = this.getTranslationService();
    const lang = tService.currentLang();
    const prefix = '/' + lang;
    const formattedUrl = url.startsWith('/') ? url : '/' + url;
    
    let externalUrl = formattedUrl;
    if (!formattedUrl.startsWith(prefix + '/') && formattedUrl !== prefix) {
      externalUrl = prefix + (formattedUrl === '/' ? '' : formattedUrl);
    }
    
    super.replaceState(state, title, externalUrl, queryParams);
  }
}
