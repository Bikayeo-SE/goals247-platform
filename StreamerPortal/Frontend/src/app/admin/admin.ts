import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { Api, AdminSessionRow, AdminTrackingOverviewResponse, AdminUserRow } from '../services/api';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { LiveSessionRealtime, LiveSessionRow } from '../services/live-session-realtime';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

@Component({
  selector: 'app-admin',
  standalone: true,
  imports: [CommonModule, FormsModule, AppHeader, TranslatePipe],
  templateUrl: './admin.html',
  styleUrl: './admin.scss',
})
export class Admin implements OnInit, OnDestroy {
  private static readonly TRACKING_REFRESH_INTERVAL_MS = 60000;
  private static readonly TRACKING_COUNTDOWN_INTERVAL_MS = 1000;
  activeTab: 'live' | 'history' = 'live';
  nicknameOptions: string[] = [];
  selectedNickname = '';
  sessions: AdminSessionRow[] = [];
  trackingDays = 7;
  trackingData: AdminTrackingOverviewResponse | null = null;
  loading = false;
  trackingLoading = false;
  errorKey = '';
  trackingErrorKey = '';
  private signalRUnsubscribe: (() => void) | null = null;
  private trackingRefreshTimer: ReturnType<typeof window.setTimeout> | null = null;
  private trackingCountdownTimer: ReturnType<typeof window.setInterval> | null = null;
  private trackingNextRefreshAtMs: number | null = null;
  trackingLastLoadedAt: Date | null = null;
  trackingNextRefreshInSeconds: number | null = null;
  trackingAutoRefreshPaused = false;
  private readonly handleVisibilityChange = () => {
    if (document.hidden) {
      this.pauseTrackingAutoRefresh();
      return;
    }

    this.resumeTrackingAutoRefresh({ refreshNow: true });
  };
  
  private api = inject(Api);
  private router = inject(Router);
  private liveRealtimeService = inject(LiveSessionRealtime);

  ngOnInit() {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || role !== 'Admin') {
      this.router.navigate(['/login']);
      return;
    }

    this.loadNicknameOptions();
    this.loadTracking();
    this.startTrackingAutoRefresh();
    document.addEventListener('visibilitychange', this.handleVisibilityChange);
    this.loadSessions('live');

    this.signalRUnsubscribe = this.liveRealtimeService.init((rows) => {
      if (this.activeTab !== 'live') {
        return;
      }

      const filter = this.selectedNickname.trim().toLowerCase();
      const onlyLive = (rows || []).filter((r) => r?.status === 'live');
      const filtered = filter ? onlyLive.filter((r) => (r.streamerNickname || '').toLowerCase() === filter) : onlyLive;

      this.sessions = filtered.map((r) => ({
        id: r.id,
        title: r.title,
        status: r.status,
        startDatetime: r.startDatetime,
        endDatetime: r.endDatetime,
        streamerNickname: r.streamerNickname,
        createdAt: r.createdAt,
      }));
    });
  }

  ngOnDestroy(): void {
    if (this.signalRUnsubscribe) {
      this.signalRUnsubscribe();
      this.signalRUnsubscribe = null;
    }
    document.removeEventListener('visibilitychange', this.handleVisibilityChange);
    this.clearTrackingRefreshTimer();
    this.clearTrackingCountdownTimer();
  }

  switchTab(tab: 'live' | 'history') {
    this.activeTab = tab;
    this.errorKey = '';
    this.loadSessions(tab === 'live' ? 'live' : 'end');
  }

  applyFilter() {
    if (this.activeTab === 'live') {
      this.loadSessions('live');
      return;
    }
    this.loadSessions('end');
  }

  loadTracking(options?: { silent?: boolean }) {
    const silent = !!options?.silent && !!this.trackingData;
    if (!silent) {
      this.trackingLoading = true;
      this.trackingErrorKey = '';
    }
    this.api.adminGetTracking(this.trackingDays).subscribe({
      next: (data) => {
        this.trackingData = data;
        this.trackingLastLoadedAt = new Date();
        this.trackingLoading = false;
        this.trackingErrorKey = '';
        this.scheduleTrackingAutoRefresh();
      },
      error: (err: unknown) => {
        this.trackingLoading = false;
        this.trackingErrorKey = 'admin.tracking_load_failed';
        this.scheduleTrackingAutoRefresh();
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  trackingStatusBadgeKey(): string {
    if (!this.trackingData) {
      return 'admin.tracking_status_unknown_short';
    }

    return this.trackingData.health.isHealthy
      ? 'admin.tracking_status_healthy_short'
      : 'admin.tracking_status_attention_short';
  }

  trackingStatusBadgeClasses(): string {
    if (this.trackingData?.health?.isHealthy) {
      return 'border-emerald-700/60 bg-emerald-950/40 text-emerald-200';
    }

    return 'border-amber-700/60 bg-amber-950/30 text-amber-100';
  }

  formatTrackingRefreshCountdown(seconds: number | null | undefined): string {
    if (typeof seconds !== 'number' || seconds < 0) {
      return '-';
    }

    const minutes = Math.floor(seconds / 60);
    const remainingSeconds = seconds % 60;
    return `${minutes}:${remainingSeconds.toString().padStart(2, '0')}`;
  }

  private startTrackingAutoRefresh() {
    this.trackingAutoRefreshPaused = document.hidden;
    this.startTrackingCountdown();

    if (!this.trackingAutoRefreshPaused) {
      this.scheduleTrackingAutoRefresh();
    } else {
      this.updateTrackingRefreshCountdown();
    }
  }

  private scheduleTrackingAutoRefresh(delayMs = Admin.TRACKING_REFRESH_INTERVAL_MS) {
    if (this.trackingAutoRefreshPaused) {
      return;
    }

    this.clearTrackingRefreshTimer();
    this.trackingNextRefreshAtMs = Date.now() + delayMs;
    this.updateTrackingRefreshCountdown();

    this.trackingRefreshTimer = window.setTimeout(() => {
      this.trackingNextRefreshAtMs = null;
      this.updateTrackingRefreshCountdown();
      this.loadTracking({ silent: true });
    }, delayMs);
  }

  private pauseTrackingAutoRefresh() {
    this.trackingAutoRefreshPaused = true;
    this.clearTrackingRefreshTimer();
    this.trackingNextRefreshAtMs = null;
    this.updateTrackingRefreshCountdown();
  }

  private resumeTrackingAutoRefresh(options?: { refreshNow?: boolean }) {
    this.trackingAutoRefreshPaused = false;

    if (options?.refreshNow) {
      this.loadTracking({ silent: true });
      return;
    }

    this.scheduleTrackingAutoRefresh();
  }

  private startTrackingCountdown() {
    this.clearTrackingCountdownTimer();
    this.updateTrackingRefreshCountdown();
    this.trackingCountdownTimer = window.setInterval(() => {
      this.updateTrackingRefreshCountdown();
    }, Admin.TRACKING_COUNTDOWN_INTERVAL_MS);
  }

  private updateTrackingRefreshCountdown() {
    if (this.trackingAutoRefreshPaused || !this.trackingNextRefreshAtMs) {
      this.trackingNextRefreshInSeconds = null;
      return;
    }

    const remainingMs = Math.max(0, this.trackingNextRefreshAtMs - Date.now());
    this.trackingNextRefreshInSeconds = Math.ceil(remainingMs / 1000);
  }

  private clearTrackingRefreshTimer() {
    if (!this.trackingRefreshTimer) {
      return;
    }

    window.clearTimeout(this.trackingRefreshTimer);
    this.trackingRefreshTimer = null;
  }

  private clearTrackingCountdownTimer() {
    if (!this.trackingCountdownTimer) {
      return;
    }

    window.clearInterval(this.trackingCountdownTimer);
    this.trackingCountdownTimer = null;
  }

  loadSessions(status: string) {
    this.loading = true;
    this.errorKey = '';
    const nickname = this.selectedNickname.trim();
    this.api.adminGetSessions(status, nickname || undefined).subscribe({
      next: (rows) => {
        this.sessions = Array.isArray(rows) ? rows : [];
        this.loading = false;
      },
      error: (err: unknown) => {
        this.loading = false;
        this.errorKey = 'admin.load_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  loadNicknameOptions() {
    this.api.adminGetUsers().subscribe({
      next: (rows) => {
        const all = Array.isArray(rows) ? rows : [];
        const nicknames = all
          .filter((u: AdminUserRow) => u?.role === 'Streamer' && !!u?.nickname)
          .map((u: AdminUserRow) => (u.nickname || '').trim())
          .filter((n: string) => !!n);

        const set = new Set<string>();
        for (const n of nicknames) {
          set.add(n);
        }

        this.nicknameOptions = Array.from(set).sort((a, b) => a.localeCompare(b));
      },
      error: () => {},
    });
  }

  durationText(row: AdminSessionRow): string {
    const start = row.startDatetime ? new Date(row.startDatetime) : null;
    const end = row.endDatetime ? new Date(row.endDatetime) : null;
    if (!start || Number.isNaN(start.getTime())) {
      return '-';
    }
    const to = end && !Number.isNaN(end.getTime()) ? end : (row.status === 'live' ? new Date() : null);
    if (!to) {
      return '-';
    }
    const seconds = Math.max(0, Math.floor((to.getTime() - start.getTime()) / 1000));
    const h = Math.floor(seconds / 3600);
    const m = Math.floor((seconds % 3600) / 60);
    const s = seconds % 60;
    if (h > 0) {
      return `${h}h ${m}m`;
    }
    if (m > 0) {
      return `${m}m ${s}s`;
    }
    return `${s}s`;
  }

  formatTrackingNumber(value: number | null | undefined): string {
    return typeof value === 'number' ? value.toLocaleString() : '-';
  }

  logout() {
    localStorage.removeItem('sp_token');
    localStorage.removeItem('sp_role');
    localStorage.removeItem('sp_profile_complete');
    localStorage.removeItem('sp_nickname');
    this.router.navigate(['/login']);
  }
}
