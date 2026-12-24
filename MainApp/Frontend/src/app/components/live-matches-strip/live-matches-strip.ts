import { CommonModule, DOCUMENT } from '@angular/common';
import { AfterViewInit, Component, ElementRef, OnDestroy, OnInit, ViewChild, computed, effect, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Match } from '../../models/match.model';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { MatchService } from '../../services/match';

@Component({
  selector: 'app-live-matches-strip',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './live-matches-strip.html'
})
export class LiveMatchesStripComponent implements OnInit, AfterViewInit, OnDestroy {
  private matchService = inject(MatchService);
  private readonly document = inject(DOCUMENT);

  public readonly items = this.matchService.liveFeed;
  public readonly hasItems = computed(() => this.items().length > 0);
  public readonly connectionState = this.matchService.connectionState;

  private unsubscribeRealtime: (() => void) | null = null;
  private ro?: ResizeObserver;

  @ViewChild('root') rootRef?: ElementRef<HTMLElement>;

  constructor() {
    // effect() must run in an injection context (constructor/field initializer),
    // not in ngOnInit (otherwise it throws NG0203).
    effect(() => {
      if (!this.hasItems()) {
        this.document.documentElement.style.setProperty('--live-strip-height', '0px');
      }
    });
  }

  ngOnInit(): void {
    this.matchService.fetchLiveFeedOnce();
    // Ensure we have a single SignalR connection via MatchService.
    this.unsubscribeRealtime = this.matchService.initSignalR(() => void 0);
  }

  ngAfterViewInit(): void {
    if (typeof window === 'undefined') return;
    const update = () => {
      const el = this.rootRef?.nativeElement;
      if (!el || !this.hasItems()) return;
      const h = Math.ceil(el.getBoundingClientRect().height);
      this.document.documentElement.style.setProperty('--live-strip-height', `${h}px`);
    };

    // Observe size changes (responsive / translations / content changes).
    if (typeof ResizeObserver !== 'undefined') {
      this.ro = new ResizeObserver(() => update());
      if (this.rootRef?.nativeElement) this.ro.observe(this.rootRef.nativeElement);
    }

    // First measurement after view init.
    queueMicrotask(() => update());
  }

  ngOnDestroy(): void {
    this.unsubscribeRealtime?.();
    this.unsubscribeRealtime = null;

    this.ro?.disconnect();
    this.ro = undefined;
    this.document.documentElement.style.setProperty('--live-strip-height', '0px');
  }

  public scoreText(m: Match): string {
    const h = m.homeScore ?? '-';
    const a = m.awayScore ?? '-';
    return `${h} - ${a}`;
  }

  public minuteText(m: Match): string {
    // The Match model has an elapsed field. status is still useful when elapsed=0.
    if (m.elapsed && m.elapsed > 0) return `${m.elapsed}'`;
    const s = (m.status || '').toUpperCase();
    if (s === 'HT') return 'HT';
    if (s === 'FT') return 'FT';
    if (s === '1H' || s === '2H' || s === 'LIVE') return 'LIVE';
    return s || 'LIVE';
  }
}
