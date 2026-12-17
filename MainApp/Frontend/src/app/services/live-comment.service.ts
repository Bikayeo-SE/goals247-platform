import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import * as signalR from '@microsoft/signalr';
import { Observable } from 'rxjs';
import { ViewerAuthService } from './viewer-auth.service';

export interface LiveComment {
  id: string;
  roomId: string;
  userId: string;
  username: string;
  name: string;
  content: string;
  createdAtUtc: string;
}

@Injectable({
  providedIn: 'root'
})
export class LiveCommentService {
  private http = inject(HttpClient);
  private auth = inject(ViewerAuthService);

  private hubConnection: signalR.HubConnection | undefined;
  private hubStartPromise: Promise<void> | null = null;
  private readonly listeners = new Set<(comment: LiveComment) => void>();
  private activeRoomId: string | null = null;

  getRecent(roomId: string, limit = 50): Observable<LiveComment[]> {
    return this.http.get<LiveComment[]>(`/api/livestream/rooms/${encodeURIComponent(roomId)}/comments?limit=${limit}`);
  }

  init(roomId: string, onReceive: (comment: LiveComment) => void): () => void {
    this.listeners.add(onReceive);
    this.joinRoom(roomId);
    return () => {
      this.listeners.delete(onReceive);
      if (this.listeners.size === 0 && this.activeRoomId === roomId) {
        this.leaveRoom(roomId);
      }
    };
  }

  joinRoom(roomId: string) {
    if (typeof window === 'undefined') return;
    if (!roomId) return;
    this.activeRoomId = roomId;
    this.ensureHub().then(() => {
      this.hubConnection?.invoke('JoinRoom', roomId).catch(() => {});
    });
  }

  leaveRoom(roomId: string) {
    if (typeof window === 'undefined') return;
    if (!roomId) return;
    if (this.activeRoomId === roomId) {
      this.activeRoomId = null;
    }
    this.ensureHub().then(() => {
      this.hubConnection?.invoke('LeaveRoom', roomId).catch(() => {});
    });
  }

  send(roomId: string, content: string): Promise<void> {
    if (typeof window === 'undefined') return Promise.resolve();
    return this.ensureHub().then(() => {
      if (!this.hubConnection) throw new Error('Hub not ready');
      return this.hubConnection.invoke('SendComment', roomId, content) as Promise<void>;
    });
  }

  private ensureHub(): Promise<void> {
    if (typeof window === 'undefined') return Promise.resolve();
    if (this.hubConnection && this.hubStartPromise) {
      return this.hubStartPromise;
    }

    if (!this.hubConnection) {
      this.hubConnection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/live-comments', {
          accessTokenFactory: () => this.auth.token() || ''
        })
        .withAutomaticReconnect()
        .build();

      this.hubConnection.on('ReceiveComment', (data: LiveComment) => {
        if (!data) return;
        for (const listener of this.listeners) {
          listener(data);
        }
      });

      this.hubConnection.onreconnected(() => {
        const roomId = this.activeRoomId;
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
