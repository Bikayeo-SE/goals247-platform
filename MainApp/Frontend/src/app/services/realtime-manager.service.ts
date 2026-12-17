import { Injectable, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';

export type RealtimeHubKey = 'live' | 'live-rooms' | 'live-comments';
export type RealtimeConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

type HubEntry = {
  url?: string;
  accessTokenFactory?: () => string;
  connection?: signalR.HubConnection;
  startPromise?: Promise<void>;
  state: ReturnType<typeof signal<RealtimeConnectionState>>;
  lastMessageAt: ReturnType<typeof signal<number | null>>;
  refCount: number;
  stopTimer?: ReturnType<typeof setTimeout> | null;
};

@Injectable({ providedIn: 'root' })
export class RealtimeManagerService {
  private readonly hubs = new Map<RealtimeHubKey, HubEntry>();

  private getOrCreate(key: RealtimeHubKey): HubEntry {
    const existing = this.hubs.get(key);
    if (existing) return existing;

    const entry: HubEntry = {
      state: signal<RealtimeConnectionState>('disconnected'),
      lastMessageAt: signal<number | null>(null),
      refCount: 0,
      stopTimer: null,
    };
    this.hubs.set(key, entry);
    return entry;
  }

  /**
   * Ensure a hub is configured and (lazily) created once per hubKey.
   * Can be called many times; the first call wins for url/tokenFactory.
   */
  public ensureHub(
    hubKey: RealtimeHubKey,
    url: string,
    options?: { accessTokenFactory?: () => string }
  ) {
    const entry = this.getOrCreate(hubKey);
    entry.url ??= url;
    entry.accessTokenFactory ??= options?.accessTokenFactory;

    if (entry.connection) return;

    const builder = new signalR.HubConnectionBuilder();
    if (entry.accessTokenFactory) {
      builder.withUrl(entry.url!, { accessTokenFactory: entry.accessTokenFactory });
    } else {
      builder.withUrl(entry.url!);
    }

    const connection = builder.withAutomaticReconnect().build();

    connection.onreconnecting(() => entry.state.set('reconnecting'));
    connection.onreconnected(() => entry.state.set('connected'));
    connection.onclose(() => {
      entry.state.set('disconnected');
      entry.startPromise = undefined;
    });

    entry.connection = connection;
  }

  public connectionState(hubKey: RealtimeHubKey) {
    return this.getOrCreate(hubKey).state.asReadonly();
  }

  public lastMessageAt(hubKey: RealtimeHubKey) {
    return this.getOrCreate(hubKey).lastMessageAt.asReadonly();
  }

  public async start(hubKey: RealtimeHubKey): Promise<void> {
    const entry = this.getOrCreate(hubKey);
    const conn = entry.connection;
    if (!conn) return;
    if (entry.startPromise) return entry.startPromise;

    entry.state.set('connecting');
    entry.startPromise = conn
      .start()
      .then(() => entry.state.set('connected'))
      .catch((err) => {
        entry.state.set('disconnected');
        entry.startPromise = undefined;
        throw err;
      });

    return entry.startPromise;
  }

  public async stopIfUnused(hubKey: RealtimeHubKey): Promise<void> {
    const entry = this.getOrCreate(hubKey);
    if (!entry.connection) return;
    if (entry.refCount > 0) return;
    try {
      await entry.connection.stop();
    } finally {
      entry.startPromise = undefined;
      entry.state.set('disconnected');
    }
  }

  /**
   * Avoid "disconnect flash" during fast route transitions:
   * wait a short grace period before stopping the hub.
   */
  private scheduleStopIfUnused(hubKey: RealtimeHubKey, delayMs = 6000) {
    const entry = this.getOrCreate(hubKey);
    if (entry.stopTimer) {
      clearTimeout(entry.stopTimer);
      entry.stopTimer = null;
    }
    entry.stopTimer = setTimeout(() => {
      entry.stopTimer = null;
      void this.stopIfUnused(hubKey);
    }, delayMs);
  }

  /**
   * Subscribe to a hub event. Returns an unsubscribe fn.
   * Note: ensureHub() must be called before on().
   */
  public on(
    hubKey: RealtimeHubKey,
    eventName: string,
    handler: (...args: any[]) => void
  ): () => void {
    const entry = this.getOrCreate(hubKey);
    const conn = entry.connection;
    if (!conn) {
      // Fail safe: avoid breaking UI if called before ensureHub.
      console.warn(`[RealtimeManager] Hub '${hubKey}' is not initialized for event '${eventName}'.`);
      return () => void 0;
    }

    entry.refCount += 1;
    void this.start(hubKey).catch(() => void 0);

    const wrapped = (...args: any[]) => {
      entry.lastMessageAt.set(Date.now());
      handler(...args);
    };

    conn.on(eventName, wrapped as any);

    return () => {
      try {
        conn.off(eventName, wrapped as any);
      } finally {
        entry.refCount = Math.max(0, entry.refCount - 1);
        this.scheduleStopIfUnused(hubKey);
      }
    };
  }

  public async invoke<T = any>(hubKey: RealtimeHubKey, method: string, ...args: any[]): Promise<T | undefined> {
    const entry = this.getOrCreate(hubKey);
    const conn = entry.connection;
    if (!conn) return undefined;
    await this.start(hubKey);
    return (conn.invoke(method, ...args) as Promise<T>);
  }
}
