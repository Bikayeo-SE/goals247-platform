import { Injectable, signal } from '@angular/core';

export type ThemePreference = 'light' | 'dark' | 'system';

export interface MatchesFilterPref {
  tab: number;
  selectedLeagueId: number | 'ALL';
  customStartDate?: string;
  customEndDate?: string;
}

export interface UserPreferencesState {
  version: 1;
  followedTeamIds: number[];
  followedLeagueIds: number[];
  matchesFilter?: MatchesFilterPref;
  newsTag?: string | null;
  theme?: ThemePreference;
}

const STORAGE_KEY = 'goals247_prefs_v1';

function safeParse(json: string | null): UserPreferencesState | null {
  if (!json) return null;
  try {
    const obj = JSON.parse(json);
    if (!obj || obj.version !== 1) return null;
    return obj as UserPreferencesState;
  } catch {
    return null;
  }
}

@Injectable({ providedIn: 'root' })
export class UserPreferencesService {
  private readonly stateSignal = signal<UserPreferencesState>(this.load());
  public readonly state = this.stateSignal.asReadonly();

  private load(): UserPreferencesState {
    if (typeof localStorage === 'undefined') {
      return {
        version: 1,
        followedTeamIds: [],
        followedLeagueIds: [],
        matchesFilter: undefined,
        newsTag: null,
        theme: 'system',
      };
    }

    const parsed = safeParse(localStorage.getItem(STORAGE_KEY));
    if (parsed) return parsed;
    return {
      version: 1,
      followedTeamIds: [],
      followedLeagueIds: [],
      matchesFilter: undefined,
      newsTag: null,
      theme: 'system',
    };
  }

  private persist(next: UserPreferencesState) {
    this.stateSignal.set(next);
    try {
      if (typeof localStorage === 'undefined') return;
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
    } catch {
      // ignore (quota/private mode)
    }
  }

  // Follow teams
  isTeamFollowed(teamId: number): boolean {
    return this.stateSignal().followedTeamIds.includes(teamId);
  }

  toggleTeamFollow(teamId: number) {
    const s = this.stateSignal();
    const set = new Set<number>(s.followedTeamIds);
    if (set.has(teamId)) set.delete(teamId); else set.add(teamId);
    this.persist({ ...s, followedTeamIds: Array.from(set) });
  }

  // Follow leagues
  isLeagueFollowed(leagueId: number): boolean {
    return this.stateSignal().followedLeagueIds.includes(leagueId);
  }

  toggleLeagueFollow(leagueId: number) {
    const s = this.stateSignal();
    const set = new Set<number>(s.followedLeagueIds);
    if (set.has(leagueId)) set.delete(leagueId); else set.add(leagueId);
    this.persist({ ...s, followedLeagueIds: Array.from(set) });
  }

  // Matches filter
  getMatchesFilter(): MatchesFilterPref | undefined {
    return this.stateSignal().matchesFilter;
  }

  setMatchesFilter(pref: MatchesFilterPref) {
    const s = this.stateSignal();
    this.persist({ ...s, matchesFilter: pref });
  }

  // News tag
  setNewsTag(tag: string | null) {
    const s = this.stateSignal();
    this.persist({ ...s, newsTag: tag });
  }

  // Theme
  getTheme(): ThemePreference {
    return this.stateSignal().theme ?? 'system';
  }

  setTheme(theme: ThemePreference) {
    const s = this.stateSignal();
    this.persist({ ...s, theme });
  }
}
