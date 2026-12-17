import { Component, OnInit, effect, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LeagueService } from '../../services/league.service';
import { LeagueSeason, LeagueStanding } from '../../models/league.model';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { UserPreferencesService } from '../../services/user-preferences.service';
import { SeoService } from '../../services/seo.service';
import { TranslationService } from '../../services/translation.service';

@Component({
  selector: 'app-standings',
  standalone: true,
  imports: [CommonModule, FormsModule, TranslatePipe, RouterLink],
  templateUrl: './standings.html',
  styleUrl: './standings.css'
})
export class StandingsComponent implements OnInit {
  public leagueService = inject(LeagueService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private prefs = inject(UserPreferencesService);
  private seo = inject(SeoService);
  private translation = inject(TranslationService);
  public selectedLeagueId: string = '';
  public selectedSeason: number = 0;
  public finalResults: { rank: number; teamId: string; name: string }[] | null = null;

  private defaultSelectionQueued = false;
  private formLettersCache = new Map<string, string[]>();
  private lastFetchKey: string | null = null;

  constructor() {
    effect(() => {
      const leagues = this.leagueService.leagues();
      if (leagues.length === 0) return;
      if (!this.selectedLeagueId || !this.selectedSeason) return;
      this.ensureSelectionValidAndFetch();
    });

    effect(() => {
      const leagues = this.leagueService.leagues();
      if (leagues.length === 0) return;
      if (this.selectedLeagueId || this.defaultSelectionQueued) return;

      this.defaultSelectionQueued = true;
      queueMicrotask(() => {
        if (this.selectedLeagueId) return;
        const first = this.leagueService.leagues()[0];
        if (!first) return;
        this.selectedLeagueId = first.leagueId;
        this.selectedSeason = first.availableSeasons?.[0]?.year || new Date().getFullYear();
        this.ensureSelectionValidAndFetch();
      });
    });

    effect(() => {
      this.translation.currentLang();
      if (this.selectedLeagueId) {
        this.updateSeoTags();
      }
    });
  }

  ngOnInit() {
    this.route.queryParams.subscribe(params => {
      const leagueId = params['leagueId'];
      const season = params['season'];

      if (leagueId != null && String(leagueId).trim()) {
        this.selectedLeagueId = String(leagueId);
      }

      const parsedSeason = Number(season);
      if (Number.isFinite(parsedSeason) && parsedSeason > 0) {
        this.selectedSeason = parsedSeason;
      }

      this.ensureSelectionValidAndFetch();
    });

    this.leagueService.fetchLeagues({ refresh: false });
  }

  get selectedLeague() {
    const leagues = this.leagueService.leagues();
    if (leagues.length === 0) return null;
    return leagues.find(l => l.leagueId === this.selectedLeagueId);
  }

  isSelectedLeagueFollowed(): boolean {
    const id = Number(this.selectedLeagueId);
    if (!id || Number.isNaN(id)) return false;
    return this.prefs.isLeagueFollowed(id);
  }

  toggleSelectedLeagueFollow(): void {
    const id = Number(this.selectedLeagueId);
    if (!id || Number.isNaN(id)) return;
    this.prefs.toggleLeagueFollow(id);
  }

  onLeagueChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    this.selectedLeagueId = target.value;
    const league = this.leagueService.leagues().find(l => l.leagueId === this.selectedLeagueId);
    if (league) {
      // When league changes, reset season to the most recent available one
      this.selectedSeason = league.availableSeasons?.[0]?.year || new Date().getFullYear();
      this.ensureSelectionValidAndFetch();
    }
  }

  onSeasonChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    this.selectedSeason = Number(target.value);
    if (this.selectedLeagueId && this.selectedSeason) {
      this.ensureSelectionValidAndFetch();
    }
  }

  private ensureSelectionValidAndFetch() {
    const leagues = this.leagueService.leagues();
    if (leagues.length === 0) return;

    let league = leagues.find(l => l.leagueId === this.selectedLeagueId) ?? null;
    if (!league) {
      if (!this.selectedLeagueId) return;
      this.selectedLeagueId = leagues[0]?.leagueId ?? '';
      league = leagues.find(l => l.leagueId === this.selectedLeagueId) ?? null;
    }
    if (!league) return;

    const seasons = league.availableSeasons ?? [];
    if (!this.selectedSeason || (seasons.length > 0 && !seasons.some(s => s.year === this.selectedSeason))) {
      this.selectedSeason = seasons[0]?.year || new Date().getFullYear();
    }

    if (!this.selectedLeagueId || !this.selectedSeason) return;
    const key = `${this.selectedLeagueId}:${this.selectedSeason}`;
    if (this.lastFetchKey === key) return;
    this.lastFetchKey = key;
    this.fetchAll();
    this.updateSeoTags();
  }

  private fetchAll() {
    this.finalResults = null;
    this.leagueService.fetchLeagueHub(this.selectedLeagueId, this.selectedSeason, {
      onFinalResults: (results) => {
        this.finalResults = results;
      }
    });
  }

  private updateSeoTags() {
    const league = this.selectedLeague;
    const season = this.selectedSeason;
    
    let title = this.translation.translate('standings.title') || 'League Standings';
    let description = this.translation.translate('standings.subtitle') || this.translation.translate('seo.standings.default_desc');
    
    if (league) {
      const seasonText = this.formatSeasonName(season, league.availableSeasons);
      title = `${league.name} ${seasonText} - ${title}`;
      description = this.translation.translateFormat('seo.standings.league_desc', {
        league: league.name,
        season: seasonText
      });
    }
    
    this.seo.setMetaTags({
      title,
      description,
      imageUrl: league ? `https://media.api-sports.io/football/leagues/${Number(league.leagueId)}.png` : undefined,
      urlPath: this.router.url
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

  formatSeasonName(seasonYear: number, availableSeasons: LeagueSeason[] | undefined): string {
    if (!availableSeasons) return seasonYear.toString();
    const seasonObj = availableSeasons.find(s => s.year === seasonYear);
    
    // If we have full date information
    if (seasonObj && seasonObj.startDate && seasonObj.endDate) {
      // Check if it's a dummy value from fallback (0001-01-01)
      if (seasonObj.startDate.startsWith('0001')) return seasonYear.toString();

      const startYear = new Date(seasonObj.startDate).getFullYear();
      const endYear = new Date(seasonObj.endDate).getFullYear();
      if (startYear !== endYear) {
        return `${startYear}/${endYear}`;
      }
      return startYear.toString();
    }
    
    return seasonYear.toString();
  }

  get standingsByGroup() {
    const standings = this.selectedLeague?.standings;
    if (!standings || standings.length === 0) return [];
    
    // Determine if it's grouped (like World Cup or Champions League)
    const isGrouped = standings.some(s => s.group && s.group.toLowerCase().includes('group'));
    if (!isGrouped) {
      return [{ groupName: '', standings: standings }];
    }

    const map = new Map<string, LeagueStanding[]>();
    for (const s of standings) {
      const gName = s.group || 'Group';
      if (!map.has(gName)) map.set(gName, []);
      map.get(gName)!.push(s);
    }
    
    return Array.from(map.entries()).map(([groupName, groupStandings]) => ({
      groupName,
      standings: groupStandings.sort((a, b) => a.rank - b.rank)
    })).sort((a, b) => a.groupName.localeCompare(b.groupName));
  }

  formLetters(form: string | null | undefined): string[] {
    if (!form) return [];
    const cached = this.formLettersCache.get(form);
    if (cached) return cached;
    const letters = form.split('');
    this.formLettersCache.set(form, letters);
    return letters;
  }

  trackByLeagueId(_: number, l: { leagueId: string }) {
    return l.leagueId;
  }

  trackBySeasonYear(_: number, s: LeagueSeason) {
    return s.year;
  }

  trackByFinalResult(_: number, t: { teamId: string }) {
    return t.teamId;
  }

  trackByGroup(_: number, g: { groupName: string }) {
    return g.groupName;
  }

  trackByStanding(_: number, s: LeagueStanding) {
    return s.teamId;
  }

  trackByPlayer(_: number, s: { playerId: string }) {
    return s.playerId;
  }
}
