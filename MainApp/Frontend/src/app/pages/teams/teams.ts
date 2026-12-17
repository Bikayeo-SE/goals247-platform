import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TeamService } from '../../services/team.service';
import { LeagueService } from '../../services/league.service';
import { LeagueSeason } from '../../models/league.model';
import { TranslatePipe } from '../../pipes/translate.pipe';

@Component({
  selector: 'app-teams',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  templateUrl: './teams.html',
  styleUrl: './teams.css'
})
export class TeamsComponent implements OnInit {
  public teamService = inject(TeamService);
  public leagueService = inject(LeagueService);
  
  public searchTerm = '';
  public selectedLeagueId: number = 0;
  public selectedSeason: number = 0;

  ngOnInit() {
    this.leagueService.fetchLeagues();
    this.teamService.fetchTeams();
  }

  get selectedLeague() {
    const leagues = this.leagueService.leagues();
    if (leagues.length === 0) return null;
    
    // Auto-select first league if not set
    if (!this.selectedLeagueId && leagues.length > 0) {
      this.selectedLeagueId = Number(leagues[0].leagueId);
      this.selectedSeason = leagues[0].season;
      this.loadTeams();
    }
    
    return leagues.find(l => Number(l.leagueId) === this.selectedLeagueId);
  }

  onLeagueChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    this.selectedLeagueId = Number(target.value);
    
    const league = this.leagueService.leagues().find(l => Number(l.leagueId) === this.selectedLeagueId);
    if (league) {
      this.selectedSeason = league.season;
      this.loadTeams();
    }
  }

  onSeasonChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    this.selectedSeason = Number(target.value);
    this.loadTeams();
  }

  loadTeams() {
    this.teamService.fetchTeams(this.selectedLeagueId, this.selectedSeason, this.searchTerm);
  }

  search() {
    this.loadTeams();
  }

  formatSeasonName(seasonYear: number, availableSeasons: LeagueSeason[] | undefined): string {
    if (!availableSeasons) return seasonYear.toString();
    const seasonObj = availableSeasons.find(s => s.year === seasonYear);
    
    if (seasonObj && seasonObj.startDate && seasonObj.endDate) {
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
}
