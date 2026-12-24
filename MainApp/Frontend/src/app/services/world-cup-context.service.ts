import { Injectable, OnDestroy, computed, signal } from '@angular/core';
import { LeagueService } from './league.service';
import { League } from '../models/league.model';

@Injectable()
export class WorldCupContextService implements OnDestroy {
  public readonly leagueId = signal<string | null>(null);
  public readonly season = signal<number>(new Date().getFullYear());

  public readonly league = computed<League | null>(() => {
    const id = this.leagueId();
    if (!id) return null;
    return this.leagueService.leagues().find(l => l.leagueId === id) ?? null;
  });

  private defaultPickTimer: any = null;

  constructor(private leagueService: LeagueService) {}

  init() {
    this.leagueService.fetchLeagues();
    this.ensureDefaultSelection();
  }

  setLeague(leagueId: string) {
    this.leagueId.set(leagueId);
    const league = this.leagueService.leagues().find(l => l.leagueId === leagueId);
    if (league) {
      this.season.set(league.season);
    }
  }

  setSeason(season: number) {
    this.season.set(season);
  }

  ngOnDestroy(): void {
    if (this.defaultPickTimer) clearInterval(this.defaultPickTimer);
    this.defaultPickTimer = null;
  }

  private ensureDefaultSelection() {
    // Avoid relying on `effect()`, because some contexts/Angular versions throw NG0203
    // (effect() may only be called in an injection context). Use short polling to still select
    // the default World Cup league once the leagues are loaded.
    if (typeof window === 'undefined') return;
    if (this.defaultPickTimer) return;

    const startedAt = Date.now();
    this.defaultPickTimer = setInterval(() => {
      const leagues = this.leagueService.leagues();
      if (this.leagueId() || leagues.length > 0) {
        if (!this.leagueId() && leagues.length > 0) {
          const picked = this.pickDefaultWorldCupLeague(leagues) ?? leagues[0];
          this.leagueId.set(picked.leagueId);
          this.season.set(picked.season);
        }
        clearInterval(this.defaultPickTimer);
        this.defaultPickTimer = null;
        return;
      }

      // Safety: stop after 10s so the interval does not leak if the API fails.
      if (Date.now() - startedAt > 10_000) {
        clearInterval(this.defaultPickTimer);
        this.defaultPickTimer = null;
      }
    }, 100);
  }

  private pickDefaultWorldCupLeague(leagues: League[]): League | null {
    const candidates = leagues
      .map(l => ({ league: l, score: this.worldCupScore(l.name) }))
      .filter(x => x.score > 0)
      .sort((a, b) => b.score - a.score)
      .map(x => x.league);

    return candidates[0] ?? null;
  }

  private worldCupScore(name: string): number {
    const n = name.toLowerCase();
    if (n.includes('world cup')) return 100;
    if (n.includes('fifa') && n.includes('cup')) return 80;
    if (n.includes('wc')) return 10;
    return 0;
  }
}

