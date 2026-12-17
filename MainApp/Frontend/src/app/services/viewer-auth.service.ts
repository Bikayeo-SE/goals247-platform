import { Injectable, computed, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';

export interface ViewerUser {
  id: string;
  username: string;
  name: string;
  phoneNumber?: string | null;
  createdAtUtc?: string;
  isActive: boolean;
  activatedAtUtc?: string | null;
}

export interface AuthViewerResult {
  token: string;
  user: ViewerUser;
}

export interface RegisterViewerRequest {
  username: string;
  name: string;
  password: string;
  phoneNumber?: string;
}

export interface LoginViewerRequest {
  username: string;
  password: string;
}

@Injectable({
  providedIn: 'root'
})
export class ViewerAuthService {
  private readonly apiUrl = '/api/viewer-auth';
  private readonly tokenKey = 'viewer_token';
  private readonly userKey = 'viewer_user';

  public token = signal<string | null>(null);
  public user = signal<ViewerUser | null>(null);
  public isLoggedIn = computed(() => !!this.token() && !!this.user());

  constructor(private http: HttpClient) {
    if (typeof localStorage === 'undefined') {
      return;
    }

    const token = localStorage.getItem(this.tokenKey);
    const userStr = localStorage.getItem(this.userKey);
    if (token && userStr) {
      try {
        const parsed = JSON.parse(userStr) as ViewerUser;
        this.token.set(token);
        this.user.set(parsed);
      } catch {
        localStorage.removeItem(this.tokenKey);
        localStorage.removeItem(this.userKey);
      }
    }
  }

  register(payload: RegisterViewerRequest): Observable<AuthViewerResult> {
    return this.http.post<AuthViewerResult>(`${this.apiUrl}/register`, payload).pipe(
      tap((res) => this.setSession(res))
    );
  }

  login(payload: LoginViewerRequest): Observable<AuthViewerResult> {
    return this.http.post<AuthViewerResult>(`${this.apiUrl}/login`, payload).pipe(
      tap((res) => this.setSession(res))
    );
  }

  me(): Observable<ViewerUser> {
    return this.http.get<ViewerUser>(`${this.apiUrl}/me`).pipe(
      tap((me) => {
        const current = this.token();
        if (!current) return;
        this.user.set(me);
        if (typeof localStorage !== 'undefined') {
          localStorage.setItem(this.userKey, JSON.stringify(me));
        }
      })
    );
  }

  logout(): void {
    this.token.set(null);
    this.user.set(null);
    if (typeof localStorage !== 'undefined') {
      localStorage.removeItem(this.tokenKey);
      localStorage.removeItem(this.userKey);
    }
  }

  private setSession(res: AuthViewerResult) {
    const token = res?.token || null;
    const user = res?.user || null;
    if (!token || !user) return;

    this.token.set(token);
    this.user.set(user);
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem(this.tokenKey, token);
      localStorage.setItem(this.userKey, JSON.stringify(user));
    }
  }
}
