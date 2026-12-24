import { Injectable, signal, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Player } from '../models/player.model';
import { Team } from '../models/team.model';

@Injectable({
  providedIn: 'root'
})
export class PlayerService {
  private http = inject(HttpClient);
  
  private readonly playersSignal = signal<Player[]>([]);
  public readonly players = this.playersSignal.asReadonly();
  public readonly loading = signal<boolean>(true);
  
  public readonly currentPlayerDetail = signal<{player: Player, team: Team} | null>(null);
  public readonly detailLoading = signal<boolean>(true);

  public setPlayers(players: Player[]) {
    this.playersSignal.set(players);
    this.loading.set(false);
  }

  public fetchPlayers(teamId?: number, season?: number, search?: string) {
    this.loading.set(true);
    let url = `/api/v1/players?`;
    const params = new URLSearchParams();
    
    if (teamId) params.append('teamId', teamId.toString());
    if (season) params.append('season', season.toString());
    if (search && search.trim().length > 0) {
      params.append('query', search.trim());
    }

    url += params.toString();

    this.http.get<any[]>(url).subscribe({
      next: (data) => {
        // Map backend Player to frontend Player interface
        const mappedPlayers: Player[] = data.map(item => ({
          playerId: item.id?.toString() || '',
          name: item.name || '',
          teamId: item.teamId?.toString() || '',
          position: '', // Missing in backend Player entity
          nationality: item.nationality || '',
          age: item.age || 0,
          height: item.height ? parseInt(item.height) : 0,
          weight: item.weight ? parseInt(item.weight) : 0,
          photoUrl: item.photo || `https://media.api-sports.io/football/players/${item.id}.png`,
          statistics: item.statistics || []
        }));
        this.playersSignal.set(mappedPlayers);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Error fetching players:', err);
        this.loading.set(false);
      }
    });
  }

  public fetchPlayerDetail(id: number) {
    this.detailLoading.set(true);
    this.http.get<any>(`/api/v1/players/${id}`).subscribe({
      next: (data) => {
        const mappedPlayer: Player = {
          playerId: data.player.id?.toString() || '',
          name: data.player.name || '',
          teamId: data.player.teamId?.toString() || '',
          position: '',
          nationality: data.player.nationality || '',
          age: data.player.age || 0,
          height: data.player.height ? parseInt(data.player.height) : 0,
          weight: data.player.weight ? parseInt(data.player.weight) : 0,
          photoUrl: data.player.photo || `https://media.api-sports.io/football/players/${data.player.id}.png`,
          statistics: data.player.statistics || []
        };
        
        this.currentPlayerDetail.set({ player: mappedPlayer, team: data.team });
        this.detailLoading.set(false);
      },
      error: (err) => {
        console.error('Error fetching player details:', err);
        this.detailLoading.set(false);
      }
    });
  }
}
