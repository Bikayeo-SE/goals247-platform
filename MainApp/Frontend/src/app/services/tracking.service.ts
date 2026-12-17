import { DOCUMENT } from '@angular/common';
import { Injectable, OnDestroy, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs/operators';

type TrackingEventType = 'session_start' | 'page_view' | 'heartbeat' | 'session_end';

interface TrackingPayload {
  visitorId: string;
  sessionId: string;
  eventType: TrackingEventType;
  path?: string | null;
  referrer?: string | null;
}

@Injectable({
  providedIn: 'root',
})
export class TrackingService implements OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);

  private readonly endpoint = '/api/tracking/events';
  private readonly visitorStorageKey = 'goals247_tracking_visitor_id';
  private readonly sessionStorageKey = 'goals247_tracking_session_id';
  private readonly sessionStartedKey = 'goals247_tracking_session_started';

  private started = false;
  private lastTrackedPath = '';
  private heartbeatId: any = null;
  private routerSubscription: { unsubscribe(): void } | null = null;
  private beforeUnloadHandler = () => this.sendBeacon('session_end', this.getCurrentPath());

  start(): void {
    if (this.started || typeof window === 'undefined') {
      return;
    }

    this.started = true;
    this.ensureSessionStarted();
    this.trackPageView(this.getCurrentPath(), this.document.referrer || null);

    this.routerSubscription = this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe((event) => {
        this.trackPageView(event.urlAfterRedirects || event.url, null);
      });

    this.heartbeatId = window.setInterval(() => {
      if (this.document.visibilityState === 'visible') {
        this.track('heartbeat', this.getCurrentPath(), null);
      }
    }, 60000);

    window.addEventListener('beforeunload', this.beforeUnloadHandler);
  }

  ngOnDestroy(): void {
    if (this.heartbeatId) {
      clearInterval(this.heartbeatId);
      this.heartbeatId = null;
    }

    if (this.routerSubscription) {
      this.routerSubscription.unsubscribe();
      this.routerSubscription = null;
    }

    if (typeof window !== 'undefined') {
      window.removeEventListener('beforeunload', this.beforeUnloadHandler);
    }
  }

  private ensureSessionStarted(): void {
    if (typeof sessionStorage === 'undefined') {
      return;
    }

    if (sessionStorage.getItem(this.sessionStartedKey) === '1') {
      return;
    }

    sessionStorage.setItem(this.sessionStartedKey, '1');
    this.track('session_start', this.getCurrentPath(), this.document.referrer || null);
  }

  private trackPageView(path: string, referrer: string | null): void {
    const normalizedPath = this.normalizePath(path);
    if (!normalizedPath || normalizedPath === this.lastTrackedPath) {
      return;
    }

    this.lastTrackedPath = normalizedPath;
    this.track('page_view', normalizedPath, referrer);
  }

  private track(eventType: TrackingEventType, path: string | null, referrer: string | null): void {
    const payload: TrackingPayload = {
      visitorId: this.getVisitorId(),
      sessionId: this.getSessionId(),
      eventType,
      path: this.normalizePath(path),
      referrer: referrer || undefined,
    };

    this.http.post<{ ok: boolean }>(this.endpoint, payload).subscribe({
      error: () => {},
    });
  }

  private sendBeacon(eventType: TrackingEventType, path: string | null): void {
    if (typeof navigator === 'undefined' || typeof navigator.sendBeacon !== 'function') {
      return;
    }

    const payload: TrackingPayload = {
      visitorId: this.getVisitorId(),
      sessionId: this.getSessionId(),
      eventType,
      path: this.normalizePath(path),
    };

    const body = new Blob([JSON.stringify(payload)], { type: 'application/json' });
    navigator.sendBeacon(this.endpoint, body);
  }

  private getCurrentPath(): string {
    const url = this.router.url || (typeof window !== 'undefined' ? window.location.pathname : '/') || '/';
    return this.normalizePath(url) || '/';
  }

  private getVisitorId(): string {
    if (typeof localStorage === 'undefined') {
      return this.createId();
    }

    let visitorId = localStorage.getItem(this.visitorStorageKey);
    if (!visitorId) {
      visitorId = this.createId();
      localStorage.setItem(this.visitorStorageKey, visitorId);
    }
    return visitorId;
  }

  private getSessionId(): string {
    if (typeof sessionStorage === 'undefined') {
      return this.createId();
    }

    let sessionId = sessionStorage.getItem(this.sessionStorageKey);
    if (!sessionId) {
      sessionId = this.createId();
      sessionStorage.setItem(this.sessionStorageKey, sessionId);
    }
    return sessionId;
  }

  private createId(): string {
    if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
      return crypto.randomUUID();
    }

    return `trk_${Date.now()}_${Math.random().toString(36).slice(2, 12)}`;
  }

  private normalizePath(path: string | null | undefined): string | null {
    if (!path) {
      return null;
    }

    const normalized = path.trim();
    if (!normalized) {
      return null;
    }

    return normalized.length <= 240 ? normalized : normalized.slice(0, 240);
  }
}
