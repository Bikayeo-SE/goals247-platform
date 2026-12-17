import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { Match } from '../../../models/match.model';
import { MatchService } from '../../../services/match';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { WorldCupApiService, WorldCupBracketDto } from '../../../services/world-cup-api.service';

interface BracketMatch {
  fixture: Match;
  homeName: string;
  awayName: string;
  score: string;
}

@Component({
  selector: 'app-world-cup-bracket',
  standalone: true,
  imports: [CommonModule, TranslatePipe, RouterLink],
  templateUrl: './world-cup-bracket.html'
})
export class WorldCupBracketComponent implements OnInit, OnDestroy {
  public wc = inject(WorldCupContextService);
  public worldCupApi = inject(WorldCupApiService);
  public matchService = inject(MatchService);
  private seo = inject(SeoService);

  public loading = signal<boolean>(false);
  public error = signal<string | null>(null);
  public bracket = signal<WorldCupBracketDto | null>(null);
  private signalRUnsubscribe: (() => void) | null = null;

  public rounds = computed(() => {
    const data = this.bracket();
    if (!data) return [];

    const order: { key: string; titleKey: string }[] = [
      { key: 'r32', titleKey: 'world_cup.bracket.r32' },
      { key: 'r16', titleKey: 'world_cup.bracket.r16' },
      { key: 'qf', titleKey: 'world_cup.bracket.qf' },
      { key: 'sf', titleKey: 'world_cup.bracket.sf' },
      { key: 'third_place', titleKey: 'world_cup.bracket.third_place' },
      { key: 'final', titleKey: 'world_cup.bracket.final' }
    ];

    return order
      .map(({ key, titleKey }) => {
        const fixtures = data.rounds?.[key] ?? [];
        const matches: BracketMatch[] = fixtures.map(f => {
          let homeName = f.homeTeamName;
          let awayName = f.awayTeamName;
          let score = f.homeScore !== null && f.awayScore !== null ? `${f.homeScore}-${f.awayScore}` : '-';

          // Handle placeholders for TBD matches
          if (!homeName || homeName === 'Unknown Team' || f.homeTeamId === null || f.homeTeamId === 0) {
            homeName = 'TBD';
          }
          if (!awayName || awayName === 'Unknown Team' || f.awayTeamId === null || f.awayTeamId === 0) {
            awayName = 'TBD';
          }

          // If the match is completely undetermined, maybe show a generic label, 
          // but API-Football often sets the names to something like "1st Group A" in homeTeamName
          // We keep whatever they provide, but default to TBD if it's strictly empty/unknown.

          return {
            fixture: f,
            homeName,
            awayName,
            score
          };
        });
        return { titleKey, matches };
      })
      .filter(r => r.matches.length > 0);
  });

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.fetchBracket(leagueId, season);
      }
    );
  }

  ngOnInit() {
    this.seo.setMetaTags({
      title: 'World Cup 2026 Knockout Bracket - Tournament Bracket',
      description: 'View World Cup 2026 knockout stage bracket. Follow the tournament progression from Round of 16 through to the Final.',
      keywords: 'World Cup bracket, knockout stage, tournament bracket, World Cup 2026, international football, match brackets',
      urlPath: '/world-cup/bracket'
    });

    this.signalRUnsubscribe = this.matchService.initSignalR((liveMatches) => {
      const leagueId = Number(this.wc.leagueId() ?? 0);
      if (!leagueId) return;

      const current = this.bracket();
      if (!current) return;

      const updates = (liveMatches || []).filter(m => m.leagueId === leagueId);
      if (updates.length === 0) return;

      const { rounds, changed } = this.reconcileRoundsByFixtureId(current.rounds ?? {}, updates);
      if (!changed) return;

      this.bracket.set({ ...current, rounds });
    });
  }

  ngOnDestroy() {
    if (this.signalRUnsubscribe) this.signalRUnsubscribe();
  }

  private fetchBracket(leagueId: number, season: number) {
    this.loading.set(true);
    this.error.set(null);

    this.worldCupApi.getBracket({ leagueId, season }).subscribe({
      next: (data) => {
        this.bracket.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Error fetching bracket:', err);
        this.error.set('Failed to load bracket');
        this.bracket.set(null);
        this.loading.set(false);
      }
    });
  }

  private reconcileRoundsByFixtureId(
    existingRounds: Record<string, Match[]>,
    updates: Match[]
  ): { rounds: Record<string, Match[]>; changed: boolean } {
    const byId = new Map<number, Match>();
    for (const m of updates) byId.set(m.id, m);

    let changed = false;
    const nextRounds: Record<string, Match[]> = {};

    for (const [key, fixtures] of Object.entries(existingRounds)) {
      let roundChanged = false;
      const merged = fixtures.map((m) => {
        const updated = byId.get(m.id);
        if (!updated) return m;
        roundChanged = true;
        return updated;
      });

      if (roundChanged) changed = true;
      nextRounds[key] = roundChanged ? merged : fixtures;
    }

    return { rounds: changed ? nextRounds : existingRounds, changed };
  }
}
