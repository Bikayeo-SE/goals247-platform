import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import * as signalR from '@microsoft/signalr';

export interface LivestreamRoom {
  id: string;
  name: string;
  nickname?: string;
  avatarUrl?: string;
  avatar_url?: string; // For backward compatibility
  start_datetime?: string;
  push_url: string;
  play_url: string;
  isActive: boolean;
  viewers: number;
  thumbnailUrl?: string;
  fixtureId?: number;
  homeTeam?: string;
  awayTeam?: string;
  homeTeamLogo?: string;
  awayTeamLogo?: string;
  matchStatus?: string;
  matchScore?: string;
  matchTime?: string;
  venueName?: string;
}

@Injectable({
  providedIn: 'root'
})
export class LivestreamService {
  private http = inject(HttpClient);
  private apiUrl = '/api/livestream';

  private hubConnection: signalR.HubConnection | undefined;
  private hubStartPromise: Promise<void> | null = null;
  private readonly liveUpdateListeners = new Set<(rooms: LivestreamRoom[]) => void>();
  private activeViewerRoomId: string | null = null;

  getRooms(): Observable<LivestreamRoom[]> {
    return this.http.get<LivestreamRoom[]>(`${this.apiUrl}/rooms`);
  }

  getRoom(id: string): Observable<LivestreamRoom> {
    return this.http.get<LivestreamRoom>(`${this.apiUrl}/rooms/${id}`);
  }

  createRoom(name: string): Observable<LivestreamRoom> {
    return this.http.post<LivestreamRoom>(`${this.apiUrl}/rooms`, { name });
  }

  initSignalR(onLiveUpdate: (rooms: LivestreamRoom[]) => void): () => void {
    this.liveUpdateListeners.add(onLiveUpdate);

    const unsubscribe = () => {
      this.liveUpdateListeners.delete(onLiveUpdate);
    };

    void this.ensureHub();

    return unsubscribe;
  }

  joinRoom(roomId: string) {
    if (typeof window === 'undefined') return;
    if (!roomId) return;
    this.activeViewerRoomId = roomId;
    this.ensureHub().then(() => {
      this.hubConnection?.invoke('JoinRoom', roomId).catch(() => {});
    });
  }

  leaveRoom(roomId: string) {
    if (typeof window === 'undefined') return;
    if (!roomId) return;
    if (this.activeViewerRoomId === roomId) {
      this.activeViewerRoomId = null;
    }
    this.ensureHub().then(() => {
      this.hubConnection?.invoke('LeaveRoom', roomId).catch(() => {});
    });
  }

  private ensureHub(): Promise<void> {
    if (typeof window === 'undefined') return Promise.resolve();
    if (this.hubConnection && this.hubStartPromise) {
      return this.hubStartPromise;
    }

    if (!this.hubConnection) {
      this.hubConnection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/live-rooms')
        .withAutomaticReconnect()
        .build();

      this.hubConnection.on('ReceiveLiveRooms', (data: LivestreamRoom[]) => {
        const payload = data || [];
        for (const listener of this.liveUpdateListeners) {
          listener(payload);
        }
      });

      this.hubConnection.onreconnected(() => {
        const roomId = this.activeViewerRoomId;
        if (roomId) {
          this.hubConnection?.invoke('JoinRoom', roomId).catch(() => {});
        }
      });
    }

    if (!this.hubStartPromise) {
      this.hubStartPromise = this.hubConnection.start().catch(() => {});
    }

    return this.hubStartPromise;
  }
}
