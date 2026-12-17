import { Component, computed, inject, signal, ElementRef, ViewChild, HostListener, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { TranslationService, Language } from '../../services/translation.service';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { ViewerAuthService } from '../../services/viewer-auth.service';
import { GlobalSearchService } from '../../services/global-search.service';
import { ThemeService } from '../../services/theme.service';
import { LivestreamService } from '../../services/livestream.service';

@Component({
  selector: 'app-header',
  templateUrl: './header.html',
  styleUrl: './header.css',
  standalone: true,
  imports: [CommonModule, RouterLink, RouterLinkActive, TranslatePipe]
})
export class HeaderComponent implements OnInit, OnDestroy {
  public translationService = inject(TranslationService);
  public router = inject(Router);
  public auth = inject(ViewerAuthService);
  public globalSearch = inject(GlobalSearchService);
  public theme = inject(ThemeService);
  private livestreamService = inject(LivestreamService);
  @ViewChild('accountMenuRoot') accountMenuRoot!: ElementRef<HTMLElement>;

  public currentLang = computed(() => this.translationService.currentLang());
  public accountMenuOpen = signal<boolean>(false);
  public hasActiveLivestream = signal<boolean>(false);
  private signalRUnsubscribe: (() => void) | null = null;
  private lastMeRefreshAt = 0;

  ngOnInit(): void {
    // Check initial live state via REST
    this.livestreamService.getRooms().subscribe({
      next: (rooms) => {
        const hasLive = (rooms || []).some(r => r.isActive);
        this.hasActiveLivestream.set(hasLive);
      },
      error: () => {}
    });

    // Subscribe to real-time SignalR updates
    this.signalRUnsubscribe = this.livestreamService.initSignalR((rooms) => {
      const hasLive = (rooms || []).some(r => r.isActive);
      this.hasActiveLivestream.set(hasLive);
    });
  }

  ngOnDestroy(): void {
    if (this.signalRUnsubscribe) {
      this.signalRUnsubscribe();
      this.signalRUnsubscribe = null;
    }
  }

  onLanguageChange(event: Event) {
    const select = event.target as HTMLSelectElement;
    const lang = select.value as Language;
    this.translationService.setLanguage(lang);
  }

  openSearch() {
    this.globalSearch.openSearch();
  }

  cycleTheme() {
    this.theme.cycle();
  }

  @HostListener('document:keydown', ['$event'])
  onGlobalKeydown(event: KeyboardEvent) {
    if (event.key !== '/') return;
    if (event.ctrlKey || event.metaKey || event.altKey) return;

    const target = event.target as HTMLElement | null;
    const tag = target?.tagName?.toLowerCase();
    const isTyping = tag === 'input' || tag === 'textarea' || (target as any)?.isContentEditable;
    if (isTyping) return;

    event.preventDefault();
    this.openSearch();
  }

  toggleAccountMenu() {
    const next = !this.accountMenuOpen();
    this.accountMenuOpen.set(next);
    if (next) {
      this.tryRefreshMe();
    }
  }

  closeAccountMenu() {
    this.accountMenuOpen.set(false);
  }

  logout() {
    this.auth.logout();
    this.closeAccountMenu();
    this.router.navigateByUrl('/');
  }

  returnUrl(): string {
    return this.router.url || '/';
  }

  private tryRefreshMe() {
    if (!this.auth.isLoggedIn()) return;
    const now = Date.now();
    if (now - this.lastMeRefreshAt < 5000) return;
    this.lastMeRefreshAt = now;
    this.auth.me().subscribe({
      next: () => {},
      error: (err: unknown) => {
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.auth.logout();
        }
      }
    });
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent) {
    if (!this.accountMenuOpen()) return;
    const target = event.target as Node | null;
    const root = this.accountMenuRoot?.nativeElement;
    if (!target || !root) return;
    if (root.contains(target)) return;
    this.closeAccountMenu();
  }

  isMatchesActive(): boolean {
    const url = this.router.url;
    return url.startsWith('/matches') || url.startsWith('/match/');
  }

  isNewsActive(): boolean {
    const url = this.router.url;
    return url === '/' || url.startsWith('/?') || url.startsWith('/news/');
  }
}
