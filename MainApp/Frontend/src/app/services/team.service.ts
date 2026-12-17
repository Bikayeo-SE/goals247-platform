import { Injectable, signal, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Team } from '../models/team.model';
import { Match } from '../models/match.model';
import { LeagueStanding } from '../models/league.model';
import { Coach } from '../models/coach.model';
import { PlayerService } from './player.service';

@Injectable({
  providedIn: 'root'
})
export class TeamService {
  private http = inject(HttpClient);
  private playerService = inject(PlayerService);
  
  // State for /teams
  private readonly teamsSignal = signal<Team[]>([]);
  public readonly teams = this.teamsSignal.asReadonly();
  public readonly loading = signal<boolean>(true);
  
  // State for /teams/:id
  public readonly currentTeamDetail = signal<{team: Team, venue: any} | null>(null);
  public readonly currentTeamFixtures = signal<Match[]>([]);
  public readonly currentTeamStandings = signal<any[]>([]);
  public readonly currentTeamCoaches = signal<Coach[]>([]);
  public readonly detailLoading = signal<boolean>(true);

  public fetchTeams(leagueId?: number, season?: number, search?: string) {
    this.loading.set(true);
    let url = `/api/v1/teams?`;
    const params = new URLSearchParams();
    
    if (leagueId) params.append('leagueId', leagueId.toString());
    if (season) params.append('season', season.toString());
    if (search && search.trim().length > 0) {
      params.append('query', search.trim());
    }

    url += params.toString();

    this.http.get<Team[]>(url).subscribe({
      next: (data) => {
        this.teamsSignal.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Error fetching teams:', err);
        this.loading.set(false);
      }
    });
  }

  public fetchTeamDetail(id: number) {
    this.detailLoading.set(true);
    this.http.get<{team: Team, venue: any}>(`/api/v1/teams/${id}`).subscribe({
      next: (data) => {
        this.currentTeamDetail.set(data);
        this.detailLoading.set(false);
      },
      error: (err) => {
        console.error('Error fetching team details:', err);
        this.detailLoading.set(false);
      }
    });
  }

  public fetchTeamFixtures(id: number, season?: number, leagueId?: number) {
    let url = `/api/v1/teams/${id}/fixtures`;
    const params = new URLSearchParams();
    
    if (season) params.append('season', season.toString());
    if (leagueId) params.append('leagueId', leagueId.toString());
    
    const qs = params.toString();
    if (qs) url += '?' + qs;

    this.http.get<Match[]>(url).subscribe({
      next: (data) => this.currentTeamFixtures.set(data),
      error: (err) => console.error('Error fetching team fixtures:', err)
    });
  }

  public fetchTeamPlayers(id: number, season?: number) {
    let url = `/api/v1/teams/${id}/players`;
    if (season) url += `?season=${season}`;

    this.http.get<any[]>(url).subscribe({
      next: (data) => {
        const mappedPlayers = data.map(item => ({
          playerId: item.id?.toString() || '',
          name: item.name || '',
          teamId: item.teamId?.toString() || '',
          position: '',
          nationality: item.nationality || '',
          age: item.age || 0,
          height: item.height ? parseInt(item.height) : 0,
          weight: item.weight ? parseInt(item.weight) : 0,
          photoUrl: item.photo || `https://media.api-sports.io/football/players/${item.id}.png`,
          statistics: item.statistics || []
        }));
        this.playerService.setPlayers(mappedPlayers);
      },
      error: (err) => console.error('Error fetching team players:', err)
    });
  }

  public fetchTeamStandings(id: number) {
    this.http.get<any[]>(`/api/v1/teams/${id}/standings`).subscribe({
      next: (data) => this.currentTeamStandings.set(data),
      error: (err) => console.error('Error fetching team standings:', err)
    });
  }

  public fetchTeamCoaches(id: number) {
    this.http.get<Coach[]>(`/api/v1/teams/${id}/coaches`).subscribe({
      next: (data) => this.currentTeamCoaches.set(data),
      error: (err) => console.error('Error fetching team coaches:', err)
    });
  }
}
