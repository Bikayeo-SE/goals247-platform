import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { OracleFixtureDetail, OracleNext24h } from '../models/oracle.model';

@Injectable({
  providedIn: 'root'
})
export class OracleService {
  private http = inject(HttpClient);
  private apiUrl = '/api/v1/oracle/next-24h';
  private detailUrl = '/api/v1/oracle/fixtures';

  private readonly dataSignal = signal<OracleNext24h | null>(null);
  public readonly data = this.dataSignal.asReadonly();

  public readonly loading = signal<boolean>(true);
  public readonly error = signal<string | null>(null);

  public fetchNext24h() {
    this.loading.set(true);
    this.error.set(null);

    this.http.get<OracleNext24h>(this.apiUrl).subscribe({
      next: (payload) => {
        this.dataSignal.set(payload);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load oracle data:', err);
        this.error.set('Failed to load oracle predictions');
        this.loading.set(false);
      }
    });
  }

  public getFixtureDetail(fixtureId: number) {
    return this.http.get<OracleFixtureDetail>(`${this.detailUrl}/${fixtureId}`);
  }
}
