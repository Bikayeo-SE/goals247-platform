import { Component, OnInit, OnDestroy, inject, signal, computed, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { TeamService } from '../../services/team.service';
import { PlayerService } from '../../services/player.service';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { UserPreferencesService } from '../../services/user-preferences.service';
import { LeagueService } from '../../services/league.service';
import { SeoService } from '../../services/seo.service';
import { TranslationService } from '../../services/translation.service';

interface LeagueOption {
  leagueId: number;
  name: string;
  seasons: number[];
}

@Component({
  selector: 'app-team-detail',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe, FormsModule],
  templateUrl: './team-detail.html',
  styleUrl: './team-detail.css'
})
export class TeamDetailComponent implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  public teamService = inject(TeamService);
  public playerService = inject(PlayerService);
  public leagueService = inject(LeagueService);
  private prefs = inject(UserPreferencesService);
  private seo = inject(SeoService);
  private translation = inject(TranslationService);
  
  public activeTab: 'overview' | 'standings' | 'squad' | 'fixtures' = 'overview';
  private teamId = signal<number>(0);
  public selectedLeagueId = signal<number>(0);
  public selectedSeason = signal<number>(0);

  constructor() {
    effect(() => {
      const detail = this.teamService.currentTeamDetail();
      if (detail) {
        const title = this.translation.translateFormat('seo.team.title', { team: detail.team.name });
        const description = this.translation.translateFormat('seo.team.desc', {
          team: detail.team.name,
          country: detail.team.country || 'N/A',
          venue: detail.venue?.name || 'N/A',
          capacity: detail.venue?.capacity || 'N/A',
        });
        this.seo.setMetaTags({
          title,
          description,
          imageUrl: detail.team.logo || undefined,
          urlPath: this.router.url
        });

        const teamSchema: Record<string, unknown> = {
          "@context": "https://schema.org",
          "@type": "SportsTeam",
          name: detail.team.name,
          description,
          url: `https://goals247.net${this.router.url}`,
          logo: detail.team.logo || undefined,
          sport: "Football"
        };

        this.seo.setStructuredData(teamSchema);
      }
    });
  }

  public isFollowed = computed(() => {
    const id = this.teamId();
    if (!id) return false;
    return this.prefs.isTeamFollowed(id);
  });

  private leagueMap = computed(() => {
    const map = new Map<number, { name: string }>();
    for (const l of this.leagueService.leagues()) {
      const id = Number(l.leagueId);
      if (!Number.isFinite(id) || id <= 0) continue;
      map.set(id, { name: l.name });
    }
    return map;
  });

  public leagueNameById(leagueId: number): string | null {
    if (!leagueId) return null;
    return this.leagueMap().get(Number(leagueId))?.name ?? null;
  }

  public leagueLogoById(leagueId: number): string {
    return `https://media.api-sports.io/football/leagues/${Number(leagueId)}.png`;
  }

  public availableLeagues = computed<LeagueOption[]>(() => {
    const raw = this.teamService.currentTeamStandings() ?? [];
    const grouped = new Map<number, { name: string; seasons: Set<number> }>();
    
    for (const s of raw) {
      const lid = Number(s?.leagueId ?? 0);
      const season = Number(s?.season ?? 0);
      if (!lid || !season) continue;
      
      if (!grouped.has(lid)) {
        grouped.set(lid, { 
          name: this.leagueNameById(lid) ?? `League #${lid}`, 
          seasons: new Set() 
        });
      }
      grouped.get(lid)!.seasons.add(season);
    }
    
    const result: LeagueOption[] = [];
    for (const [lid, info] of grouped) {
      result.push({
        leagueId: lid,
        name: info.name,
        seasons: [...info.seasons].sort((a, b) => b - a)
      });
    }
    return result.sort((a, b) => a.name.localeCompare(b.name));
  });

  public availableSeasons = computed<number[]>(() => {
    const lid = this.selectedLeagueId();
    if (!lid) return [];
    const league = this.availableLeagues().find(l => l.leagueId === lid);
    return league?.seasons ?? [];
  });

  public sortedStandings = computed(() => {
    const list = (this.teamService.currentTeamStandings() ?? []) as any[];
    const copy = [...list];
    copy.sort((a, b) => {
      const sa = Number(a?.season ?? 0);
      const sb = Number(b?.season ?? 0);
      if (sa !== sb) return sb - sa;

      const la = this.leagueNameById(Number(a?.leagueId ?? 0)) ?? '';
      const lb = this.leagueNameById(Number(b?.leagueId ?? 0)) ?? '';
      return la.localeCompare(lb);
    });
    return copy;
  });

  ngOnInit() {
    this.route.params.subscribe(params => {
      const id = Number(params['id']);
      this.teamId.set(id);
      if (id) {
        this.loadTeamData();
      }
    });
  }

  ngOnDestroy() {
    this.teamService.currentTeamDetail.set(null);
    this.teamService.currentTeamFixtures.set([]);
    this.teamService.currentTeamStandings.set([]);
    this.teamService.currentTeamCoaches.set([]);
  }

  loadTeamData() {
    const id = this.teamId();
    this.teamService.fetchTeamDetail(id);
    this.teamService.fetchTeamStandings(id);
    this.teamService.fetchTeamCoaches(id);
    this.leagueService.fetchLeagues({ refresh: false });
    
    const lid = this.selectedLeagueId();
    const season = this.selectedSeason();
    this.teamService.fetchTeamFixtures(id, season || undefined, lid || undefined);
    this.teamService.fetchTeamPlayers(id, season || undefined);
  }

  onLeagueChange(leagueId: number) {
    this.selectedLeagueId.set(leagueId);
    
    const league = this.availableLeagues().find(l => l.leagueId === leagueId);
    const firstSeason = league?.seasons?.[0] ?? 0;
    this.selectedSeason.set(firstSeason);
    
    this.reloadFilteredData();
  }

  onSeasonChange(season: number) {
    this.selectedSeason.set(season);
    this.reloadFilteredData();
  }

  private reloadFilteredData() {
    const id = this.teamId();
    const lid = this.selectedLeagueId();
    const season = this.selectedSeason();
    this.teamService.fetchTeamFixtures(id, season || undefined, lid || undefined);
    this.teamService.fetchTeamPlayers(id, season || undefined);
  }

  selectTab(tab: 'overview' | 'standings' | 'squad' | 'fixtures') {
    this.activeTab = tab;
  }

  goLeagueStandings(leagueId: number, season: number): void {
    const lid = Number(leagueId);
    const s = Number(season);
    if (!Number.isFinite(lid) || lid <= 0) return;
    if (!Number.isFinite(s) || s <= 0) return;

    this.router.navigate(['/standings'], {
      queryParams: { leagueId: String(lid), season: s }
    });
  }

  toggleFollow() {
    const id = this.teamId();
    if (!id) return;
    this.prefs.toggleTeamFollow(id);
  }

  goTeam(event: MouseEvent, teamId: number): void {
    if (!teamId) return;
    event.preventDefault();
    event.stopPropagation();
    this.router.navigate(['/teams', teamId]);
  }

  formatSeasonName(seasonYear: number): string {
    const league = this.availableLeagues().find(l => l.leagueId === this.selectedLeagueId());
    if (!league) return seasonYear.toString();
    
    const standings = this.teamService.currentTeamStandings() as any[];
    const standing = standings.find((s: any) => s?.leagueId === this.selectedLeagueId() && s?.season === seasonYear);
    if (standing) return seasonYear.toString();
    
    return seasonYear.toString();
  }

  public formatDateTime(dateStr: string): string {
    const d = new Date(dateStr);
    const day = String(d.getDate()).padStart(2, '0');
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const hours = String(d.getHours()).padStart(2, '0');
    const mins = String(d.getMinutes()).padStart(2, '0');
    return `${hours}:${mins} ${day}/${month}`;
  }
}
