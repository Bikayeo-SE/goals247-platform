import { TestBed } from '@angular/core/testing';
import { BrowserTestingModule } from '@angular/platform-browser/testing';
import { SeoService } from './seo.service';
import { TranslationService } from './translation.service';

describe('SeoService', () => {
  beforeEach(async () => {
    // Ensure language is stable for each test
    localStorage.setItem('app_lang', 'vi');

    await TestBed.configureTestingModule({
      imports: [BrowserTestingModule]
    }).compileComponents();
  });

  afterEach(() => {
    // Cleanup head tags created by Meta service between tests
    document.getElementById('canonical-link')?.remove();
    document.getElementById('hreflang-en')?.remove();
    document.getElementById('hreflang-vi')?.remove();
    document.getElementById('hreflang-zh')?.remove();
    document.getElementById('hreflang-th')?.remove();
    document.getElementById('hreflang-default')?.remove();
  });

  it('should set title, meta and link tags with current locale prefix', () => {
    const seo = TestBed.inject(SeoService);
    const translation = TestBed.inject(TranslationService);
    translation.setLanguage('vi', false);

    seo.setMetaTags({
      title: 'Matches',
      description: 'Matches page description',
      urlPath: '/matches?tab=live'
    });

    const origin = document.location.origin;

    expect(document.title).toBe('Matches | Goals247 - Tin tức bóng đá 24/7, Kết quả & Chuyển nhượng');
    expect(document.querySelector('meta[name="description"]')?.getAttribute('content')).toBe('Matches page description');

    const canonical = document.getElementById('canonical-link') as HTMLLinkElement | null;
    expect(canonical?.getAttribute('href')).toBe(`${origin}/vi/matches`);

    const hrefEn = (document.getElementById('hreflang-en') as HTMLLinkElement | null)?.getAttribute('href');
    const hrefVi = (document.getElementById('hreflang-vi') as HTMLLinkElement | null)?.getAttribute('href');
    const hrefDefault = (document.getElementById('hreflang-default') as HTMLLinkElement | null)?.getAttribute('href');

    expect(hrefVi).toBe(`${origin}/vi/matches`);
    expect(hrefEn).toBe(`${origin}/en/matches`);
    expect(hrefDefault).toBe(`${origin}/en/matches`);
  });

  it('should build canonical for home as /:lang (no trailing slash)', () => {
    const seo = TestBed.inject(SeoService);
    const translation = TestBed.inject(TranslationService);
    translation.setLanguage('vi', false);

    seo.setMetaTags({
      title: '',
      description: 'Home page',
      urlPath: '/'
    });

    const origin = document.location.origin;
    const canonical = document.getElementById('canonical-link') as HTMLLinkElement | null;
    expect(canonical?.getAttribute('href')).toBe(`${origin}/vi`);
  });
});

