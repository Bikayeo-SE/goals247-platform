import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Match } from '../models/match.model';
import type { NewsArticle } from './news-api.service';
import { TranslationService } from './translation.service';

export interface WorldCupOverviewDto {
  leagueId: number;
  season: number;
  timezone: string;
  generatedAtUtc: string;
  featureFlags?: {
    digest: boolean;
    editorialNews: boolean;
    bracket: boolean;
    bestThirdPlaced: boolean;
  };
  fixturesSyncedAtUtc?: string | null;
  standingsSyncedAtUtc?: string | null;
  playersSyncedAtUtc?: string | null;
  fixtures: Match[];
  standings?: { rankings: any[] } | null;
  players?: { scorers: any[] } | null;
}

export interface WorldCupBracketDto {
  leagueId: number;
  season: number;
  generatedAtUtc: string;
  rounds: Record<string, Match[]>;
}

export interface WorldCupDigestItem {
  id: string;
  leagueId: number;
  season: number;
  type: string;
  title: string;
  summary: string;
  eventTime: string;
  createdAt: string;
  updatedAt: string;
  fixtureId?: number | null;
  teamId?: number | null;
  playerId?: number | null;
}

export interface CursorPageDto<T> {
  items: T[];
  nextCursor?: string | null;
  generatedAtUtc: string;
}

export interface WorldCupDigestResponseDto extends CursorPageDto<WorldCupDigestItem> {
  leagueId: number;
  season: number;
}

export interface WorldCupNewsResponseDto extends CursorPageDto<NewsArticle> {
  leagueId: number;
  season: number;
}

@Injectable({
  providedIn: 'root'
})
export class WorldCupApiService {
  private http = inject(HttpClient);
  private translation = inject(TranslationService);
  private apiUrl = '/api/v1/world-cup';

  public getOverview(params: {
    leagueId: number;
    season: number;
    startDate?: string;
    endDate?: string;
    fixturesLimit?: number;
    round?: string;
  }) {
    const qs = new URLSearchParams();
    qs.set('leagueId', String(params.leagueId));
    qs.set('season', String(params.season));
    if (params.startDate) qs.set('startDate', params.startDate);
    if (params.endDate) qs.set('endDate', params.endDate);
    if (params.fixturesLimit) qs.set('fixturesLimit', String(params.fixturesLimit));
    if (params.round) qs.set('round', params.round);

    return this.http.get<WorldCupOverviewDto>(`${this.apiUrl}/overview?${qs.toString()}`);
  }

  public getBracket(params: { leagueId: number; season: number }) {
    const qs = new URLSearchParams();
    qs.set('leagueId', String(params.leagueId));
    qs.set('season', String(params.season));
    return this.http.get<WorldCupBracketDto>(`${this.apiUrl}/bracket?${qs.toString()}`);
  }

  public getDigest(params: { leagueId: number; season: number; limit?: number; before?: string }) {
    const qs = new URLSearchParams();
    qs.set('leagueId', String(params.leagueId));
    qs.set('season', String(params.season));
    if (params.limit) qs.set('limit', String(params.limit));
    if (params.before) qs.set('before', params.before);
    return this.http.get<WorldCupDigestResponseDto>(`${this.apiUrl}/digest?${qs.toString()}`);
  }

  public getNews(params: { leagueId: number; season: number; limit?: number; before?: string }) {
    const qs = new URLSearchParams();
    qs.set('language', this.translation.currentLang());
    qs.set('leagueId', String(params.leagueId));
    qs.set('season', String(params.season));
    if (params.limit) qs.set('limit', String(params.limit));
    if (params.before) qs.set('before', params.before);
    return this.http.get<WorldCupNewsResponseDto>(`${this.apiUrl}/news?${qs.toString()}`);
  }
}
