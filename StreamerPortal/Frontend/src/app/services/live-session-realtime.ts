import { Injectable } from '@angular/core';
import * as signalR from '@microsoft/signalr';

export type LiveSessionRow = {
  id: string;
  streamerId: string;
  streamerNickname?: string | null;
  title: string;
  status: string;
  startDatetime?: string | null;
  endDatetime?: string | null;
  playUrl?: string | null;
  createdAt?: string | null;
};

@Injectable({
  providedIn: 'root',
})
export class LiveSessionRealtime {
  private hubConnection: signalR.HubConnection | undefined;
  private readonly listeners = new Set<(rows: LiveSessionRow[]) => void>();

  init(onUpdate: (rows: LiveSessionRow[]) => void): () => void {
    this.listeners.add(onUpdate);

    const unsubscribe = () => {
      this.listeners.delete(onUpdate);
    };

    if (this.hubConnection) {
      return unsubscribe;
    }

    this.hubConnection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/live-sessions', {
        accessTokenFactory: () => localStorage.getItem('sp_token') || '',
      })
      .withAutomaticReconnect()
      .build();

    this.hubConnection.start().catch(() => {});

    this.hubConnection.on('ReceiveLiveSessions', (data: LiveSessionRow[]) => {
      const payload = data || [];
      for (const listener of this.listeners) {
        listener(payload);
      }
    });

    return unsubscribe;
  }
}

