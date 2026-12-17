import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LeagueStanding, TopScorer } from '../../../models/league.model';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { WorldCupApiService, WorldCupOverviewDto } from '../../../services/world-cup-api.service';

interface BestThirdPlacedRow extends LeagueStanding {
  qualified: boolean;
  goalsFor: number;
}

@Component({
  selector: 'app-world-cup-groups',
  standalone: true,
  imports: [CommonModule, FormsModule, TranslatePipe, RouterLink],
  templateUrl: './world-cup-groups.html'
})
export class WorldCupGroupsComponent implements OnInit {
  public wc = inject(WorldCupContextService);
  public worldCupApi = inject(WorldCupApiService);
  private router = inject(Router);
  private seo = inject(SeoService);

  public loading = signal<boolean>(false);
  public error = signal<string | null>(null);
  public overview = signal<WorldCupOverviewDto | null>(null);

  public standings = computed<LeagueStanding[]>(() => {
    const standings = this.overview()?.standings as any;
    return standings?.rankings ?? [];
  });

  public standingsByGroup = computed<{ group: string, teams: LeagueStanding[] }[]>(() => {
    const allStandings = this.standings();
    if (!allStandings.length) return [];

    const grouped = new Map<string, LeagueStanding[]>();
    for (const r of allStandings) {
      const g = r.group || 'Group';
      if (!grouped.has(g)) grouped.set(g, []);
      grouped.get(g)!.push(r);
    }

    return Array.from(grouped.entries())
      .map(([group, teams]) => ({
        group,
        teams: teams.sort((a, b) => a.rank - b.rank)
      }))
      .sort((a, b) => a.group.localeCompare(b.group));
  });

  public bestThirdEnabled = computed(() => {
    return this.overview()?.featureFlags?.bestThirdPlaced ?? false;
  });

  public bestThirdPlaced = computed<BestThirdPlacedRow[]>(() => {
    if (!this.bestThirdEnabled()) return [];

    const rankings = this.standings();
    if (!rankings.length) return [];

    const groupCount = new Set(rankings.map(r => r.group).filter(Boolean)).size;
    if (groupCount <= 0) return [];

    const qualifyCount = Math.floor((groupCount * 2) / 3);

    const thirdByGroup = new Map<string, LeagueStanding>();
    for (const r of rankings) {
      if (r.rank !== 3) continue;
      if (!r.group) continue;
      if (thirdByGroup.has(r.group)) continue;
      thirdByGroup.set(r.group, r);
    }

    const rows = Array.from(thirdByGroup.values())
      .map((r) => ({
        ...r,
        goalsFor: r.all?.goals?.for ?? 0,
        qualified: false
      }))
      .sort((a, b) => {
        if (b.points !== a.points) return b.points - a.points;
        if (b.goalsDiff !== a.goalsDiff) return b.goalsDiff - a.goalsDiff;
        if (b.goalsFor !== a.goalsFor) return b.goalsFor - a.goalsFor;
        return (a.teamName ?? '').localeCompare(b.teamName ?? '');
      })
      .map((r, idx) => ({
        ...r,
        qualified: idx < qualifyCount
      }));

    return rows;
  });

  public topScorers = computed<TopScorer[]>(() => {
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
      .slice(0, 20);
  });

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.fetchOverview(leagueId, season);
      }
    );
  }

  ngOnInit() {
    this.seo.setMetaTags({
      title: 'World Cup 2026 Groups & Standings - Team Rankings',
      description: 'View World Cup 2026 group standings, team rankings, points and match results. Follow your team progress through the tournament.',
      keywords: 'World Cup standings, football standings, group stage, World Cup 2026, team rankings, international football',
      urlPath: '/world-cup/groups'
    });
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

  private fetchOverview(leagueId: number, season: number) {
    const start = new Date(season, 0, 1, 0, 0, 0, 0);
    const end = new Date(season, 11, 31, 23, 59, 59, 999);

    this.loading.set(true);
    this.error.set(null);

    this.worldCupApi
      .getOverview({ leagueId, season, startDate: start.toISOString(), endDate: end.toISOString(), fixturesLimit: 1 })
      .subscribe({
        next: (data) => {
          this.overview.set(data);
          this.loading.set(false);
        },
        error: (err) => {
          console.error('Error fetching World Cup groups data:', err);
          this.error.set('Failed to load groups');
          this.overview.set(null);
          this.loading.set(false);
        }
      });
  }
}
