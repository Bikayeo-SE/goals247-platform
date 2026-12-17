import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { MatchCardComponent } from '../../../components/match-card/match-card';
import { Match } from '../../../models/match.model';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { WorldCupApiService, WorldCupDigestItem } from '../../../services/world-cup-api.service';
import { RealtimeManagerService } from '../../../services/realtime-manager.service';

@Component({
  selector: 'app-world-cup-digest',
  standalone: true,
  imports: [CommonModule, MatchCardComponent, TranslatePipe],
  templateUrl: './world-cup-digest.html'
})
export class WorldCupDigestComponent implements OnInit, OnDestroy {
  public wc = inject(WorldCupContextService);
  public worldCupApi = inject(WorldCupApiService);
  private realtime = inject(RealtimeManagerService);
  private seo = inject(SeoService);

  public now = signal<number>(Date.now());
  private intervalId: any;
  private liveUnsub?: () => void;

  private readonly LIVE_STATUSES = new Set(['1H', '2H', 'HT', 'ET', 'BT', 'P', 'SUSP', 'INT', 'Live', 'LIVE']);
  private readonly UPCOMING_STATUSES = new Set(['Scheduled', 'NS', 'TBD']);
  private readonly FINISHED_STATUSES = new Set(['Finished', 'FT', 'AET', 'PEN']);

  public leagueIdNumber = computed(() => Number(this.wc.leagueId() ?? 0));

  public liveSignal = signal<Match[]>([]);
  public todaysFixtures = signal<Match[]>([]);
  public digestItems = signal<WorldCupDigestItem[]>([]);
  public loading = signal<boolean>(false);
  public error = signal<string | null>(null);

  public todaysMatches = computed(() => {
    return this.todaysFixtures();
  });

  public liveMatches = computed(() => {
    const fromSignalR = this.liveSignal();
    if (fromSignalR.length > 0) return fromSignalR;
    return this.todaysMatches().filter(m => this.LIVE_STATUSES.has(m.status));
  });

  public upcomingMatches = computed(() => {
    const now = this.now();
    return this.todaysMatches()
      .filter(m => this.UPCOMING_STATUSES.has(m.status) && new Date(m.date).getTime() > now)
      .sort((a, b) => new Date(a.date).getTime() - new Date(b.date).getTime())
      .slice(0, 12);
  });

  public finishedMatches = computed(() => {
    return this.todaysMatches()
      .filter(m => this.FINISHED_STATUSES.has(m.status))
      .sort((a, b) => new Date(b.date).getTime() - new Date(a.date).getTime())
      .slice(0, 12);
  });

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.liveSignal.set([]);
        const start = new Date(season, 0, 1, 0, 0, 0, 0).toISOString();
        const end = new Date(season, 11, 31, 23, 59, 59, 999).toISOString();
        this.fetchTodayAndDigest(leagueId, season, start, end);
      }
    );
  }

  ngOnInit() {
    this.seo.setMetaTags({
      title: 'World Cup 2026 Live Digest - Live Match Updates',
      description: 'Follow World Cup 2026 live match updates and daily digest. Real-time match events, scores and news.',
      keywords: 'live football, World Cup live updates, World Cup 2026, live scores, match updates, sports digest',
      urlPath: '/world-cup/digest'
    });

    if (typeof window !== 'undefined') {
      this.intervalId = setInterval(() => this.now.set(Date.now()), 1000);
      this.realtime.ensureHub('live', '/hubs/live');
      this.liveUnsub = this.realtime.on('live', 'ReceiveLiveMatches', (data: Match[]) => {
        const leagueId = this.leagueIdNumber();
        if (!leagueId) {
          this.liveSignal.set([]);
          return;
        }
        const payload = (data || []) as Match[];
        this.liveSignal.set(payload.filter(m => m.leagueId === leagueId));
      });
    }
  }

  ngOnDestroy() {
    if (this.intervalId) clearInterval(this.intervalId);
    this.liveUnsub?.();
    this.liveUnsub = undefined;
  }

  isUpcoming(match: Match): boolean {
    const diff = new Date(match.date).getTime() - this.now();
    return diff > 0 && diff <= 60 * 60 * 1000;
  }

  formatEventTime(iso: string): string {
    const d = new Date(iso);
    return d.toLocaleString(undefined, { hour: '2-digit', minute: '2-digit', day: '2-digit', month: 'short' });
  }

  private fetchTodayAndDigest(leagueId: number, season: number, start: string, end: string) {
    this.loading.set(true);
    this.error.set(null);

    this.worldCupApi
      .getOverview({ leagueId, season, startDate: start, endDate: end, fixturesLimit: 200 })
      .subscribe({
        next: (data) => {
          this.todaysFixtures.set(data.fixtures ?? []);
          this.loading.set(false);
        },
        error: (err) => {
          console.error('Error fetching today fixtures:', err);
          this.todaysFixtures.set([]);
          this.loading.set(false);
          this.error.set('Failed to load today fixtures');
        }
      });

    this.worldCupApi.getDigest({ leagueId, season, limit: 30 }).subscribe({
      next: (data) => this.digestItems.set(data.items ?? []),
      error: (err) => {
        console.error('Error fetching digest:', err);
        this.digestItems.set([]);
      }
    });
  }

  private getUtcBounds(date: Date): { start: string; end: string } {
    const start = new Date(date.getFullYear(), date.getMonth(), date.getDate(), 0, 0, 0, 0);
    const end = new Date(date.getFullYear(), date.getMonth(), date.getDate(), 23, 59, 59, 999);
    return { start: start.toISOString(), end: end.toISOString() };
  }
}
