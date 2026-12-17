import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { forkJoin, of, Subject } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, finalize, map, switchMap } from 'rxjs/operators';
import { TranslationService } from './translation.service';

export type GlobalSearchGroup = 'teams' | 'players' | 'leagues' | 'newsTags';

export interface GlobalSearchItem {
  group: GlobalSearchGroup;
  id: string;
  title: string;
  subtitle?: string;
  imageUrl?: string;
  route?: any[]; // routerLink commands
}

@Injectable({ providedIn: 'root' })
export class GlobalSearchService {
  private http = inject(HttpClient);
  private translation = inject(TranslationService);

  public readonly open = signal(false);
  public readonly query = signal('');
  public readonly loading = signal(false);
  public readonly error = signal<string | null>(null);
  public readonly results = signal<GlobalSearchItem[]>([]);

  private query$ = new Subject<string>();

  constructor() {
    this.query$
      .pipe(
        map(q => q.trim()),
        debounceTime(220),
        distinctUntilChanged(),
        switchMap(q => {
          if (q.length < 2) {
            this.loading.set(false);
            this.error.set(null);
            this.results.set([]);
            return of([]);
          }

          this.loading.set(true);
          this.error.set(null);
          return this.search(q).pipe(finalize(() => this.loading.set(false)));
        })
      )
      .subscribe({
        next: (items) => this.results.set(items),
        error: () => this.error.set('search.error'),
      });
  }

  public openSearch(initialQuery: string = '') {
    this.open.set(true);
    this.setQuery(initialQuery);
  }

  public closeSearch() {
    this.open.set(false);
    this.setQuery('');
    this.results.set([]);
    this.error.set(null);
  }

  public setQuery(q: string) {
    this.query.set(q);
    this.query$.next(q);
  }

  private search(q: string) {
    const teams$ = this.http.get<any[]>(`/api/v1/teams?query=${encodeURIComponent(q)}`).pipe(
      catchError(() => of([]))
    );

    const players$ = this.http.get<any[]>(`/api/v1/players?query=${encodeURIComponent(q)}`).pipe(
      catchError(() => of([]))
    );

    const leagues$ = this.http.get<any[]>(`/api/v1/leagues/available?search=${encodeURIComponent(q)}`).pipe(
      catchError(() => of([]))
    );

    // News search by free text is not supported in current API; we surface tag suggestions.
    const tags$ = this.http.get<any>(`/api/v1/news/tags?language=${encodeURIComponent(this.translation.currentLang())}&limit=50`).pipe(
      map((dto: any) => (dto?.items ?? []) as string[]),
      map((tags: string[]) => tags.filter(t => t.toLowerCase().includes(q.toLowerCase())).slice(0, 8)),
      catchError(() => of([] as string[]))
    );

    return forkJoin({ teams: teams$, players: players$, leagues: leagues$, tags: tags$ }).pipe(
      map(({ teams, players, leagues, tags }) => {
        const items: GlobalSearchItem[] = [];

        for (const t of (teams ?? []).slice(0, 6)) {
          items.push({
            group: 'teams',
            id: String(t.id ?? t.teamId ?? ''),
            title: t.name ?? '',
            subtitle: t.country ?? undefined,
            imageUrl: t.logo ?? (t.id ? `https://media.api-sports.io/football/teams/${t.id}.png` : undefined),
            route: ['/teams', t.id],
          });
        }

        for (const p of (players ?? []).slice(0, 6)) {
          items.push({
            group: 'players',
            id: String(p.id ?? p.playerId ?? ''),
            title: p.name ?? '',
            subtitle: p.nationality ?? undefined,
            imageUrl: p.photo ?? (p.id ? `https://media.api-sports.io/football/players/${p.id}.png` : undefined),
            route: ['/players', p.id],
          });
        }

        for (const l of (leagues ?? []).slice(0, 6)) {
          items.push({
            group: 'leagues',
            id: String(l.id ?? l.leagueId ?? ''),
            title: l.name ?? '',
            subtitle: l.countryCode ?? l.country ?? undefined,
            imageUrl: l.id ? `https://media.api-sports.io/football/leagues/${l.id}.png` : undefined,
            // Route to standings for now (best available surface)
            route: ['/standings'],
          });
        }

        for (const tag of (tags ?? [])) {
          items.push({
            group: 'newsTags',
            id: tag,
            title: tag,
            subtitle: undefined,
            route: ['/news/tag', tag],
          });
        }

        return items;
      })
    );
  }
}
