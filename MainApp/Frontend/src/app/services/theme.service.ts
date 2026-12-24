import { Injectable, signal } from '@angular/core';
import { UserPreferencesService, ThemePreference } from './user-preferences.service';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  public readonly preference = signal<ThemePreference>('system');
  public readonly resolved = signal<'light' | 'dark'>('light');

  private media?: MediaQueryList;
  private mediaListener?: (e: MediaQueryListEvent) => void;

  constructor(private prefs: UserPreferencesService) {
    const pref = this.prefs.getTheme();
    this.setPreference(pref, { persist: false });
  }

  setPreference(pref: ThemePreference, opts: { persist?: boolean } = {}) {
    const persist = opts.persist ?? true;
    this.preference.set(pref);
    if (persist) this.prefs.setTheme(pref);

    if (typeof window === 'undefined' || typeof document === 'undefined') {
      this.resolved.set(pref === 'dark' ? 'dark' : 'light');
      return;
    }

    if (pref === 'system') {
      this.bindSystem();
      this.applyResolved(this.media?.matches ? 'dark' : 'light');
    } else {
      this.unbindSystem();
      this.applyResolved(pref);
    }
  }

  cycle() {
    const cur = this.preference();
    const next: ThemePreference = cur === 'system' ? 'light' : cur === 'light' ? 'dark' : 'system';
    this.setPreference(next);
  }

  private applyResolved(theme: 'light' | 'dark') {
    this.resolved.set(theme);
    try {
      if (theme === 'dark') document.documentElement.dataset['theme'] = 'dark';
      else delete (document.documentElement.dataset as any)['theme'];
    } catch {
      // ignore
    }
  }

  private bindSystem() {
    if (this.media) return;
    this.media = window.matchMedia?.('(prefers-color-scheme: dark)') ?? undefined;
    if (!this.media) return;
    this.mediaListener = (e) => {
      if (this.preference() !== 'system') return;
      this.applyResolved(e.matches ? 'dark' : 'light');
    };
    this.media.addEventListener?.('change', this.mediaListener);
  }

  private unbindSystem() {
    if (this.media && this.mediaListener) {
      this.media.removeEventListener?.('change', this.mediaListener);
    }
    this.media = undefined;
    this.mediaListener = undefined;
  }
}
