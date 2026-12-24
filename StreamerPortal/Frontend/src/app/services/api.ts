import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { map, timeout } from 'rxjs/operators';

export interface StreamerData {
  id: string;
  name: string;
  pushUrl: string;
  streamKey: string;
  status: 'Live' | 'Offline';
  viewers: number;
  lastStream: string;
}

export interface LoginResult {
  token: string;
  role: string;
  username: string;
  profileComplete: boolean;
  nickname?: string | null;
}

export interface ProfileResult {
  id: string;
  username: string;
  role: string;
  name?: string | null;
  nickname?: string | null;
  birthday?: string | null;
  email?: string | null;
  profileComplete: boolean;
  avatarUpdatedAt?: string | null;
  avatarUrl?: string | null;
}

export interface AdminSessionRow {
  id: string;
  title: string;
  status: string;
  startDatetime?: string | null;
  endDatetime?: string | null;
  streamerNickname?: string | null;
  createdAt?: string | null;
}

export interface AdminUserRow {
  id: string;
  username: string;
  role: string;
  name?: string | null;
  nickname?: string | null;
  birthday?: string | null;
  email?: string | null;
  profileComplete: boolean;
  avatarUpdatedAt?: string | null;
  avatarUrl?: string | null;
}

export interface AdminLiveHoursOverviewRow {
  streamerId: string;
  streamerUsername: string;
  streamerNickname?: string | null;
  sessionCount: number;
  totalSeconds: number;
  totalHours: number;
  currency?: string | null;
  currentRatePerHour?: number | null;
  totalPay?: number | null;
}

export interface AdminLiveHoursOverview {
  fromUtc: string;
  toUtc: string;
  rows: AdminLiveHoursOverviewRow[];
}

export interface AdminLiveHoursDetailSessionRow {
  id: string;
  title: string;
  status: string;
  startDatetime?: string | null;
  endDatetime?: string | null;
  durationSeconds: number;
  pay?: number | null;
}

export interface AdminLiveHoursDetail {
  streamerId: string;
  streamerUsername: string;
  streamerNickname?: string | null;
  fromUtc: string;
  toUtc: string;
  totalSeconds: number;
  totalHours: number;
  currency?: string | null;
  totalPay?: number | null;
  sessionCount: number;
  sessions: AdminLiveHoursDetailSessionRow[];
}

export interface AdminStreamerRateRow {
  ratePerHour: number;
  currency: string;
  effectiveFromUtc: string;
  createdAtUtc: string;
}

export interface AdminStreamerRatesResponse {
  streamerId: string;
  streamerUsername: string;
  streamerNickname?: string | null;
  currency: string;
  currentRate?: { ratePerHour: number; currency: string; effectiveFromUtc: string } | null;
  history: AdminStreamerRateRow[];
}

export interface AdminViewerActivationDelayDaysResponse {
  days: number;
}

export interface AdminViewerUserRow {
  id: string;
  username: string;
  name: string;
  phoneNumber?: string | null;
  createdAtUtc: string;
  isActive: boolean;
  activatedAtUtc?: string | null;
}

export interface AdminViewerUserSearchResponse {
  items: AdminViewerUserRow[];
  total: number;
  page: number;
  pageSize: number;
}

export interface AdminTrackingTopPageRow {
  path: string;
  views: number;
  uniqueVisitors: number;
  lastSeenUtc: string;
}

export interface AdminTrackingCountryRow {
  countryCode: string;
  countryName: string;
  events: number;
  uniqueVisitors: number;
  lastSeenUtc: string;
}

export interface AdminTrackingEventTypeRow {
  eventType: string;
  count: number;
}

export interface AdminTrackingDailyRow {
  dayUtc: string;
  pageViews: number;
  sessions: number;
  uniqueVisitors: number;
}

export interface AdminTrackingRecentEventRow {
  eventType: string;
  path?: string | null;
  userRole?: string | null;
  username?: string | null;
  countryCode?: string | null;
  countryName?: string | null;
  createdAtUtc: string;
}

export interface AdminTrackingOverviewResponse {
  fromUtc: string;
  toUtc: string;
  days: number;
  health: {
    isHealthy: boolean;
    state: string;
    messageKey: string;
    lastAttemptUtc?: string | null;
    lastSuccessUtc?: string | null;
    consecutiveFailures: number;
  };
  overview: {
    totalEvents: number;
    totalPageViews: number;
    uniqueVisitors: number;
    uniqueSessions: number;
    onlineNow: number;
  };
  topPages: AdminTrackingTopPageRow[];
  topCountries: AdminTrackingCountryRow[];
  eventTypes: AdminTrackingEventTypeRow[];
  daily: AdminTrackingDailyRow[];
  recentEvents: AdminTrackingRecentEventRow[];
}

@Injectable({
  providedIn: 'root',
})
export class Api {
  private http = inject(HttpClient);

  login(credentials: { username: string; password: string }): Observable<LoginResult> {
    return this.http.post<LoginResult>('/api/auth/login', credentials);
  }

  getAdminData(): Observable<StreamerData[]> {
    return this.http.get<Array<{ id: string; username: string }>>('/api/admin/streamers').pipe(
      timeout(8000),
      map((rows) =>
        rows.map((r) => ({
          id: r.id,
          name: r.username,
          pushUrl: '',
          streamKey: '',
          status: 'Offline' as const,
          viewers: 0,
          lastStream: '-',
        }))
      )
    );
  }

  adminGetSessions(status: string, nickname?: string): Observable<AdminSessionRow[]> {
    const params: any = { status };
    if (nickname) {
      params.nickname = nickname;
    }
    return this.http.get<AdminSessionRow[]>('/api/admin/sessions', { params }).pipe(timeout(15000));
  }

  adminGetUsers(): Observable<AdminUserRow[]> {
    return this.http.get<AdminUserRow[]>('/api/admin/users').pipe(timeout(15000));
  }

  adminUpdateUser(id: string, payload: { name: string; nickname: string; birthday: string; email: string }): Observable<AdminUserRow> {
    return this.http.put<AdminUserRow>(`/api/admin/users/${id}`, payload).pipe(timeout(15000));
  }

  adminGetLiveHoursOverview(fromIso: string, toIso: string): Observable<AdminLiveHoursOverview> {
    const params: any = { from: fromIso, to: toIso };
    return this.http.get<AdminLiveHoursOverview>('/api/admin/live-hours/streamers', { params }).pipe(timeout(15000));
  }

  adminGetLiveHoursDetail(streamerId: string, fromIso: string, toIso: string): Observable<AdminLiveHoursDetail> {
    const params: any = { from: fromIso, to: toIso };
    return this.http.get<AdminLiveHoursDetail>(`/api/admin/live-hours/streamers/${streamerId}`, { params }).pipe(timeout(15000));
  }

  adminGetStreamerRates(streamerId: string): Observable<AdminStreamerRatesResponse> {
    return this.http.get<AdminStreamerRatesResponse>(`/api/admin/streamers/${streamerId}/hourly-rates`).pipe(timeout(15000));
  }

  adminAddStreamerRate(streamerId: string, payload: { ratePerHour: number; effectiveFrom: string }): Observable<AdminStreamerRatesResponse> {
    return this.http.post<AdminStreamerRatesResponse>(`/api/admin/streamers/${streamerId}/hourly-rates`, payload).pipe(timeout(15000));
  }

  adminGetViewerActivationDelayDays(): Observable<AdminViewerActivationDelayDaysResponse> {
    return this.http.get<AdminViewerActivationDelayDaysResponse>('/api/admin/settings/viewer-activation-delay-days').pipe(timeout(15000));
  }

  adminSetViewerActivationDelayDays(days: number): Observable<AdminViewerActivationDelayDaysResponse> {
    return this.http.put<AdminViewerActivationDelayDaysResponse>('/api/admin/settings/viewer-activation-delay-days', { days }).pipe(timeout(15000));
  }

  adminSearchViewers(params: { q?: string; active?: boolean | null; page?: number; pageSize?: number }): Observable<AdminViewerUserSearchResponse> {
    const query: any = {};
    if (params.q) query.q = params.q;
    if (params.active === true || params.active === false) query.active = params.active;
    if (params.page) query.page = params.page;
    if (params.pageSize) query.pageSize = params.pageSize;
    return this.http.get<AdminViewerUserSearchResponse>('/api/admin/viewers', { params: query }).pipe(timeout(15000));
  }

  adminSetViewerActive(id: string, isActive: boolean): Observable<AdminViewerUserRow> {
    return this.http.put<AdminViewerUserRow>(`/api/admin/viewers/${encodeURIComponent(id)}/active`, { isActive }).pipe(timeout(15000));
  }

  adminGetTracking(days = 7): Observable<AdminTrackingOverviewResponse> {
    const params: any = { days };
    return this.http.get<AdminTrackingOverviewResponse>('/api/admin/tracking', { params }).pipe(timeout(15000));
  }

  getMe(): Observable<ProfileResult> {
    return this.http.get<ProfileResult>('/api/me').pipe(timeout(8000));
  }

  updateMyProfile(payload: { name: string; nickname: string; birthday: string; email: string }): Observable<ProfileResult> {
    return this.http.put<ProfileResult>('/api/me/profile', payload).pipe(timeout(15000));
  }

  uploadMyAvatar(file: File): Observable<{ avatarUpdatedAt: string; avatarUrl: string }> {
    const form = new FormData();
    form.append('file', file);
    return this.http.put<{ avatarUpdatedAt: string; avatarUrl: string }>('/api/me/avatar', form).pipe(timeout(15000));
  }

  deleteMyAvatar(): Observable<{ message: string }> {
    return this.http.delete<{ message: string }>('/api/me/avatar').pipe(timeout(15000));
  }

  createLive(title: string, fixtureId?: number | null, thumbnailBase64?: string | null): Observable<any> {
    const payload: any = { title };
    if (fixtureId) {
      payload.fixtureId = fixtureId;
    }
    if (thumbnailBase64) {
      payload.thumbnailBase64 = thumbnailBase64;
    }
    return this.http.post<any>('/api/streamer/live/create', payload).pipe(timeout(15000));
  }

  listLives(): Observable<any[]> {
    return this.http.get<any[]>('/api/streamer/live').pipe(timeout(15000));
  }

  getUpcomingFixtures(): Observable<any[]> {
    return this.http.get<any[]>('/api/streamer/fixtures/upcoming').pipe(timeout(15000));
  }
}
