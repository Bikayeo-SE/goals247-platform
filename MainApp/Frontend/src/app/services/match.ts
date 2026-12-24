import { Injectable, signal, computed, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Match } from '../models/match.model';
import { RealtimeManagerService } from './realtime-manager.service';

@Injectable({
  providedIn: 'root'
})
export class MatchService {
  private http = inject(HttpClient);
  private realtime = inject(RealtimeManagerService);
  private apiUrl = '/api/v1/fixtures';

  // State
  private readonly matchesSignal = signal<Match[]>([]);
  public readonly matches = this.matchesSignal.asReadonly();
  public readonly loading = signal<boolean>(true);
  public readonly error = signal<string | null>(null);

  // Next 24h matches for the "What's on today?" section
  private readonly next24hMatchesSignal = signal<Match[]>([]);
  public readonly next24hMatches = this.next24hMatchesSignal.asReadonly();
  public readonly next24hLoading = signal<boolean>(true);
  public readonly next24hError = signal<string | null>(null);

  // Realtime live feed (independent from page list)
  private readonly liveFeedSignal = signal<Match[]>([]);
  public readonly liveFeed = this.liveFeedSignal.asReadonly();

  // SignalR connection state (shared hub via RealtimeManager)
  public readonly connectionState = this.realtime.connectionState('live');
  public readonly lastLiveAt = signal<number | null>(null);

  private readonly liveUpdateListeners = new Set<(matches: Match[]) => void>();
  private readonly fixtureDetailListeners = new Set<(fixtureId: number, payload: any) => void>();
  private liveHubUnsub?: () => void;
  private fixtureHubUnsub?: () => void;
  private realtimeConsumers = 0;

  public readonly liveMatches = computed(() => this.matchesSignal().filter(m => m.status === 'Live' || m.status === '1H' || m.status === '2H' || m.status === 'HT'));
  public readonly upcomingMatches = computed(() => this.matchesSignal().filter(m => m.status === 'Scheduled' || m.status === 'NS' || m.status === 'TBD'));
  public readonly finishedMatches = computed(() => this.matchesSignal().filter(m => m.status === 'Finished' || m.status === 'FT' || m.status === 'AET' || m.status === 'PEN'));

  public fetchLiveFeedOnce() {
    const url = `${this.apiUrl}/live`;
    this.http.get<Match[]>(url).subscribe({
      next: (data) => {
        this.liveFeedSignal.set(data || []);
        this.lastLiveAt.set(Date.now());
      },
      error: () => this.liveFeedSignal.set([]),
    });
  }

  public fetchLiveMatches() {
    this.loading.set(true);
    this.error.set(null);
    const url = `${this.apiUrl}/live`;
    
    this.http.get<Match[]>(url).subscribe({
      next: (data) => {
        const payload = data || [];
        this.matchesSignal.set(payload);
        this.liveFeedSignal.set(payload);
        this.lastLiveAt.set(Date.now());
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load live matches:', err);
        this.error.set('Failed to load matches');
        this.loading.set(false);
      }
    });
  }

  public fetchMatches(date?: string, startDate?: string, endDate?: string) {
    this.loading.set(true);
    this.error.set(null);
    let url = this.apiUrl;
    
    if (startDate && endDate) {
      url += `?startDate=${startDate}&endDate=${endDate}`;
    } else if (date) {
      url += `?date=${date}`;
    }

    this.http.get<Match[]>(url).subscribe({
      next: (data) => {
        this.matchesSignal.set(data || []);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load matches:', err);
        this.error.set('Failed to load matches');
        this.loading.set(false);
      }
    });
  }

  public fetchNext24hMatches() {
    this.next24hLoading.set(true);
    this.next24hError.set(null);
    const url = `${this.apiUrl}/next-24h`;

    this.http.get<Match[]>(url).subscribe({
      next: (data) => {
        this.next24hMatchesSignal.set(data || []);
        this.next24hLoading.set(false);
      },
      error: (err) => {
        console.error('Failed to load matches for the next 24h:', err);
        this.next24hError.set('Failed to load matches');
        this.next24hLoading.set(false);
      }
    });
  }

  public getMatchById(id: string) {
    return this.http.get<Match>(`${this.apiUrl}/${id}`);
  }

  public getMatchDetails(id: string) {
    return this.http.get<any>(`${this.apiUrl}/${id}/details`);
  }

  public getMatchOdds(id: string) {
    return this.http.get<any>(`${this.apiUrl}/${id}/odds`);
  }
  
  public getMatchPrediction(id: string) {
    return this.http.get<any>(`${this.apiUrl}/${id}/predictions`);
  }

  public getMatchH2H(team1: number, team2: number) {
    return this.http.get<any>(`${this.apiUrl}/h2h?team1=${team1}&team2=${team2}`);
  }

  public initSignalR(onLiveUpdate: (matches: Match[]) => void): () => void {
    this.liveUpdateListeners.add(onLiveUpdate);
    this.ensureLiveHubSubscriptions();

    const unsubscribe = () => {
      this.liveUpdateListeners.delete(onLiveUpdate);
      this.releaseLiveHubSubscriptions();
    };

    return unsubscribe;
  }

  public initFixtureDetailRealtime(onUpdate: (fixtureId: number, payload: any) => void): () => void {
    this.fixtureDetailListeners.add(onUpdate);
    this.ensureLiveHubSubscriptions();

    const unsubscribe = () => {
      this.fixtureDetailListeners.delete(onUpdate);
      this.releaseLiveHubSubscriptions();
    };
    return unsubscribe;
  }

  public async subscribeFixture(fixtureId: number) {
    if (typeof window === 'undefined') return;
    const id = Number(fixtureId) || 0;
    if (id <= 0) return;
    this.realtime.ensureHub('live', '/hubs/live');
    await this.realtime.invoke('live', 'SubscribeFixture', id);
  }

  public async unsubscribeFixture(fixtureId: number) {
    if (typeof window === 'undefined') return;
    const id = Number(fixtureId) || 0;
    if (id <= 0) return;
    this.realtime.ensureHub('live', '/hubs/live');
    await this.realtime.invoke('live', 'UnsubscribeFixture', id);
  }

  public updateMatchesSignal(data: Match[]) {
    this.matchesSignal.set(data || []);
  }

  private ensureLiveHubSubscriptions() {
    if (typeof window === 'undefined') return;
    this.realtime.ensureHub('live', '/hubs/live');
    this.realtimeConsumers += 1;

    if (!this.liveHubUnsub) {
      this.liveHubUnsub = this.realtime.on('live', 'ReceiveLiveMatches', (data: Match[]) => {
        const payload = data || [];
        this.lastLiveAt.set(Date.now());
        // Always keep a single live feed source-of-truth for the app.
        this.liveFeedSignal.set(payload);
        for (const listener of this.liveUpdateListeners) {
          listener(payload);
        }
      });
    }

    if (!this.fixtureHubUnsub) {
      this.fixtureHubUnsub = this.realtime.on('live', 'ReceiveFixtureDetail', (fixtureId: number, payload: any) => {
        const id = Number(fixtureId) || 0;
        for (const listener of this.fixtureDetailListeners) {
          listener(id, payload);
        }
      });
    }
  }

  private releaseLiveHubSubscriptions() {
    this.realtimeConsumers = Math.max(0, this.realtimeConsumers - 1);
    if (this.realtimeConsumers > 0) return;

    this.liveHubUnsub?.();
    this.liveHubUnsub = undefined;
    this.fixtureHubUnsub?.();
    this.fixtureHubUnsub = undefined;
  }
}
