import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MatchCardComponent } from '../../../components/match-card/match-card';
import { Match } from '../../../models/match.model';
import { TopScorer } from '../../../models/league.model';
import { MatchService } from '../../../services/match';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { WorldCupApiService, WorldCupOverviewDto } from '../../../services/world-cup-api.service';

@Component({
  selector: 'app-world-cup-overview',
  standalone: true,
  imports: [CommonModule, RouterLink, MatchCardComponent, TranslatePipe],
  templateUrl: './world-cup-overview.html'
})
export class WorldCupOverviewComponent implements OnInit, OnDestroy {
  public wc = inject(WorldCupContextService);
  public worldCupApi = inject(WorldCupApiService);
  public matchService = inject(MatchService);
  private router = inject(Router);
  private seo = inject(SeoService);

  public now = signal<number>(Date.now());
  private intervalId: any;
  private signalRUnsubscribe: (() => void) | null = null;

  private readonly LIVE_STATUSES = new Set(['1H', '2H', 'HT', 'ET', 'BT', 'P', 'SUSP', 'INT', 'Live', 'LIVE']);
  private readonly UPCOMING_STATUSES = new Set(['Scheduled', 'NS', 'TBD']);

  public overview = signal<WorldCupOverviewDto | null>(null);
  public loading = signal<boolean>(false);
  public error = signal<string | null>(null);

  public matches = computed<Match[]>(() => this.overview()?.fixtures ?? []);

  public liveMatches = computed(() => this.matches().filter(m => this.LIVE_STATUSES.has(m.status)).slice(0, 8));
  public upcomingMatches = computed(() => {
    const now = this.now();
    return this.matches()
      .filter(m => this.UPCOMING_STATUSES.has(m.status) && new Date(m.date).getTime() > now)
      .sort((a, b) => new Date(a.date).getTime() - new Date(b.date).getTime())
      .slice(0, 10);
  });

  public standingsPreview = computed(() => {
    const standings = this.overview()?.standings as any;
    const rankings = standings?.rankings ?? [];
    return rankings.slice(0, 8);
  });

  public topScorersPreview = computed<TopScorer[]>(() => {
    const players = this.overview()?.players as any;
    const scorers = players?.scorers ?? [];
    return scorers
      .map((s: any) => ({
        playerId: s.playerId?.toString?.() ?? '',
        playerName: s.playerName ?? '',
        playerPhoto: `https://media.api-sports.io/football/players/${s.playerId}.png`,
        teamId: s.teamId?.toString?.() ?? '',
        teamName: s.teamName ?? '',
        teamLogo: `https://media.api-sports.io/football/teams/${s.teamId}.png`,
        goals: s.goals ?? 0
      }))
      .slice(0, 6);
  });

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        const start = new Date(season, 0, 1, 0, 0, 0, 0).toISOString();
        const end = new Date(season, 11, 31, 23, 59, 59, 999).toISOString();
        this.fetchOverview(leagueId, season, start, end);
      }
    );
  }

  ngOnInit() {
    // Set SEO Meta Tags
    this.seo.setMetaTags({
      title: 'World Cup Overview - Live Matches, Standings & Top Scorers',
      description: 'Get live World Cup 2026 matches, standings, top scorers and match predictions. Follow your favorite teams and players in the biggest football tournament.',
      keywords: 'World Cup 2026, World Cup matches, live football, football standings, top scorers, football predictions, international football',
      urlPath: '/world-cup/overview'
    });

    // Add JSON-LD structured data
    this.addSchemaMarkup();

    if (typeof window !== 'undefined') {
      this.intervalId = setInterval(() => this.now.set(Date.now()), 1000);
    }

    this.signalRUnsubscribe = this.matchService.initSignalR((liveMatches) => {
      const leagueId = Number(this.wc.leagueId() ?? 0);
      if (!leagueId) return;

      const current = this.overview();
      const fixtures = current?.fixtures ?? [];
      if (fixtures.length === 0) return;

      const updates = (liveMatches || []).filter(m => m.leagueId === leagueId);
      if (updates.length === 0) return;

      const merged = this.reconcileFixturesById(fixtures, updates);
      if (merged === fixtures) return;
      this.overview.set({ ...current!, fixtures: merged });
    });
  }

  ngOnDestroy() {
    if (this.intervalId) clearInterval(this.intervalId);
    if (this.signalRUnsubscribe) this.signalRUnsubscribe();
  }

  isUpcoming(matchDate: string): boolean {
    const diff = new Date(matchDate).getTime() - this.now();
    return diff > 0 && diff <= 60 * 60 * 1000;
  }

  private fetchOverview(leagueId: number, season: number, start: string, end: string) {
    this.loading.set(true);
    this.error.set(null);

    this.worldCupApi
      .getOverview({ leagueId, season, startDate: start, endDate: end, fixturesLimit: 200 })
      .subscribe({
        next: (data) => {
          this.overview.set(data);
          this.loading.set(false);
        },
        error: (err) => {
          console.error('Error fetching World Cup overview:', err);
          this.error.set('Failed to load World Cup overview');
          this.overview.set(null);
          this.loading.set(false);
        }
      });
  }

  private reconcileFixturesById(existing: Match[], updates: Match[]): Match[] {
    const byId = new Map<number, Match>();
    for (const m of updates) byId.set(m.id, m);

    let changed = false;
    const merged = existing.map((m) => {
      const updated = byId.get(m.id);
      if (!updated) return m;
      changed = true;
      return updated;
    });

    return changed ? merged : existing;
  }

  private getUtcBoundsAroundToday(beforeDays: number, afterDays: number): { start: string; end: string } {
    const today = new Date();
    const start = new Date(today);
    start.setDate(start.getDate() - beforeDays);
    start.setHours(0, 0, 0, 0);

    const end = new Date(today);
    end.setDate(end.getDate() + afterDays);
    end.setHours(23, 59, 59, 999);

    return { start: start.toISOString(), end: end.toISOString() };
  }

  private addSchemaMarkup(): void {
    const overview = this.overview();
    if (!overview) return;

    // Build BreadcrumbList schema
    const breadcrumb = {
      '@context': 'https://schema.org',
      '@type': 'BreadcrumbList',
      'itemListElement': [
        {
          '@type': 'ListItem',
          'position': 1,
          'name': 'Home',
          'item': 'https://goals247.net'
        },
        {
          '@type': 'ListItem',
          'position': 2,
          'name': 'World Cup',
          'item': 'https://goals247.net/world-cup'
        },
        {
          '@type': 'ListItem',
          'position': 3,
          'name': 'Overview',
          'item': 'https://goals247.net/world-cup/overview'
        }
      ]
    };

    // Add Event schema for live matches
    const eventSchemas: any[] = [];
    this.liveMatches().forEach((match) => {
      eventSchemas.push({
        '@context': 'https://schema.org',
        '@type': 'SportsEvent',
        'name': `${match.homeTeamName || ''} vs ${match.awayTeamName || ''}`,
        'description': `${match.homeTeamName || ''} vs ${match.awayTeamName || ''} - World Cup 2026`,
        'startDate': match.date,
        'endDate': match.date,
        'eventStatus': 'EventScheduled',
        'homeTeam': {
          '@type': 'SportsTeam',
          'name': match.homeTeamName || ''
        },
        'awayTeam': {
          '@type': 'SportsTeam',
          'name': match.awayTeamName || ''
        }
      });
    });

    // Store schemas for injection (would be used in template if needed)
    this.updatePageSchemas(breadcrumb, eventSchemas);
  }

  private updatePageSchemas(breadcrumb: any, events: any[]): void {
    // Update the page with schema.org data via Meta tags
    // This would be implemented in a real scenario using JSON-LD injection
    // For now, the schemas are structured for future implementation
  }

  goPlayer(playerId: string): void {
    if (!playerId) return;
    this.router.navigate(['/players', playerId]);
  }

  goTeam(event: MouseEvent, teamId: string): void {
    if (!teamId) return;
    event.preventDefault();
    event.stopPropagation();
    this.router.navigate(['/teams', teamId]);
  }
}
