import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { League, LeagueSeason } from '../models/league.model';
import { Subscription } from 'rxjs';
import { finalize } from 'rxjs/operators';

@Injectable({
  providedIn: 'root'
})
export class LeagueService {
  private http = inject(HttpClient);
  
  private leaguesSignal = signal<League[]>([]);
  public readonly leagues = this.leaguesSignal.asReadonly();
  public readonly loading = signal<boolean>(true);

  private leaguesFetchSub: Subscription | null = null;
  private leaguesCacheKey: string | null = null;
  private leaguesCacheAt = 0;
  private readonly leaguesCacheTtlMs = 5 * 60 * 1000;

  public fetchLeagues(options?: { refresh?: boolean; search?: string }) {
    const refresh = options?.refresh ?? false;
    const search = options?.search?.trim();
    const qs = new URLSearchParams();
    if (refresh) qs.set('refresh', 'true');
    if (search) qs.set('search', search);
    const url = qs.toString().length > 0
      ? `/api/v1/leagues/available?${qs.toString()}`
      : '/api/v1/leagues/available';

    const cacheKey = `${refresh ? '1' : '0'}|${search ?? ''}`;
    const now = Date.now();
    const cached = this.leaguesSignal();
    if (!refresh && cached.length > 0 && this.leaguesCacheKey === cacheKey && now - this.leaguesCacheAt < this.leaguesCacheTtlMs) {
      this.loading.set(false);
      return;
    }

    if (this.leaguesFetchSub && !this.leaguesFetchSub.closed && this.leaguesCacheKey === cacheKey) return;

    this.leaguesCacheKey = cacheKey;
    this.loading.set(true);
    this.leaguesFetchSub = this.http.get<any[]>(url).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: (data) => {
        const mappedLeagues: League[] = (data ?? []).map(item => {
          const availableSeasonsObj: LeagueSeason[] = item.seasons?.sort((a: any, b: any) => b.year - a.year) || [];
          const currentSeason = availableSeasonsObj.length > 0 ? availableSeasonsObj[0].year : new Date().getFullYear();
          return {
            leagueId: item.id.toString(),
            name: item.name,
            country: item.countryCode,
            tier: item.tier || 3,
            season: currentSeason,
            availableSeasons: availableSeasonsObj,
            standings: [],
            topScorers: []
          };
        }).sort((a, b) => a.tier - b.tier);
        this.leaguesSignal.set(mappedLeagues);
        this.leaguesCacheAt = Date.now();
      },
      error: (err) => {
        console.error('Error fetching leagues:', err);
      }
    });
  }

  public fetchLeagueStandings(leagueId: string, season?: number) {
    if (!season) {
      // Default to the current year when missing
      season = new Date().getFullYear();
    }
    const url = `/api/v1/standings?leagueId=${leagueId}&season=${season}`;

    return this.http.get<any>(url).subscribe({
      next: (standingData) => {
        const leagues = this.leaguesSignal();
        const idx = leagues.findIndex(l => l.leagueId === leagueId);
        if (idx >= 0) {
          const updated = [...leagues];
          // Update the standings of the current league (the DB property is Rankings)
          updated[idx] = { ...updated[idx], standings: standingData.rankings || [] };
          this.leaguesSignal.set(updated);
        }
      },
      error: (err) => {
        console.error('Error fetching league standings:', err);
      }
    });
  }

  public fetchTopScorers(leagueId: string, season?: number) {
    if (!season) season = new Date().getFullYear();
    const url = `/api/v1/leagues/${leagueId}/topscorers?season=${season}`;

    return this.http.get<any>(url).subscribe({
      next: (response) => {
        const leagues = this.leaguesSignal();
        const idx = leagues.findIndex(l => l.leagueId === leagueId);
        if (idx >= 0) {
          const updated = [...leagues];
          
          // Read the scorers from the backend response (response.scorers)
          const scorersList = response?.scorers || [];
          
          // Map backend response to TopScorer frontend interface
          const mappedScorers = scorersList.map((s: any) => ({
            playerId: s.playerId?.toString() || '',
            playerName: s.playerName || '',
            playerPhoto: `https://media.api-sports.io/football/players/${s.playerId}.png`,
            teamId: s.teamId?.toString() || '',
            teamName: s.teamName || '',
            teamLogo: `https://media.api-sports.io/football/teams/${s.teamId}.png`,
            goals: s.goals || 0
          })).slice(0, 10); // Top 10
          
          updated[idx] = { ...updated[idx], topScorers: mappedScorers };
          this.leaguesSignal.set(updated);
        }
      },
      error: (err) => {
        console.error('Error fetching top scorers:', err);
      }
    });
  }

  public fetchLeagueHub(leagueId: string, season?: number, options?: { onFinalResults?: (results: { rank: number; teamId: string; name: string }[] | null) => void }) {
    if (!season) season = new Date().getFullYear();
    const url = `/api/v1/leagues/${leagueId}/hub?season=${season}`;

    return this.http.get<any>(url).subscribe({
      next: (response) => {
        const leagues = this.leaguesSignal();
        const idx = leagues.findIndex(l => l.leagueId === leagueId);
        if (idx < 0) return;

        const updated = [...leagues];
        const standings = response?.standings?.rankings || [];

        const scorersList = response?.topScorers?.scorers || [];
        const mappedScorers = scorersList.map((s: any) => ({
          playerId: s.playerId?.toString() || '',
          playerName: s.playerName || '',
          playerPhoto: `https://media.api-sports.io/football/players/${s.playerId}.png`,
          teamId: s.teamId?.toString() || '',
          teamName: s.teamName || '',
          teamLogo: `https://media.api-sports.io/football/teams/${s.teamId}.png`,
          goals: s.goals || 0
        })).slice(0, 10);

        updated[idx] = { ...updated[idx], standings, topScorers: mappedScorers };
        this.leaguesSignal.set(updated);

        const finalsRaw = response?.finalResults || [];
        const finals = (finalsRaw || []).map((x: any) => ({
          rank: Number(x.rank),
          teamId: x.teamId?.toString() || '',
          name: x.teamName || x.name || ''
        })).sort((a: any, b: any) => a.rank - b.rank);

        options?.onFinalResults?.(finals.length > 0 ? finals : null);
      },
      error: () => {
        options?.onFinalResults?.(null);
      }
    });
  }
}
