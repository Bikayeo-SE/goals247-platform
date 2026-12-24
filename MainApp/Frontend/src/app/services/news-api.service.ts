import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { TranslationService } from './translation.service';

export interface NewsArticle {
  id: string;
  sourceName: string;
  sourceUrl: string;
  url: string;
  title: string;
  excerpt: string;
  imageUrl: string;
  status: string;
  contentText: string;
  contentImages: string[];
  contentBlocks?: NewsContentBlock[];
  detailAttemptCount: number;
  detailFetchedAt?: string | null;
  publishedAt: string;
  createdAt: string;
  updatedAt: string;
  tags: string[];
}

export interface NewsContentBlock {
  type: string;   // "p" | "img" | "h2" | "h3" | ...
  text: string;
  url: string;
  caption: string;
}

export interface CursorPageDto<T> {
  items: T[];
  nextCursor?: string | null;
  generatedAtUtc: string;
}

export interface NewsResponseDto extends CursorPageDto<NewsArticle> {
}

export interface NewsTagsResponseDto {
  items: string[];
}

@Injectable({
  providedIn: 'root'
})
export class NewsApiService {
  private http = inject(HttpClient);
  private translation = inject(TranslationService);
  private apiUrl = '/api/v1/news';

  public getNews(params?: { limit?: number; before?: string; tag?: string }) {
    const qs = new URLSearchParams();
    qs.set('language', this.translation.currentLang());
    if (params?.limit) qs.set('limit', String(params.limit));
    if (params?.before) qs.set('before', params.before);
    if (params?.tag) qs.set('tag', params.tag);
    const url = qs.toString().length > 0 ? `${this.apiUrl}?${qs.toString()}` : this.apiUrl;
    return this.http.get<NewsResponseDto>(url);
  }

  public getTopTags(limit: number = 20) {
    const qs = new URLSearchParams();
    qs.set('language', this.translation.currentLang());
    qs.set('limit', String(limit));
    return this.http.get<NewsTagsResponseDto>(`${this.apiUrl}/tags?${qs.toString()}`);
  }

  public getById(id: string) {
    return this.http.get<NewsArticle>(`${this.apiUrl}/${encodeURIComponent(id)}`);
  }
}
