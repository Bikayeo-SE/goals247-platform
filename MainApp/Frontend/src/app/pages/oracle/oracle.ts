import { Component, OnDestroy, OnInit, computed, inject, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterModule } from '@angular/router';
import { OracleService } from '../../services/oracle.service';
import { getOracleRefreshIntervalMs } from '../../services/runtime-config';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { SeoService } from '../../services/seo.service';
import { TranslationService } from '../../services/translation.service';

@Component({
  selector: 'app-oracle',
  standalone: true,
  imports: [CommonModule, TranslatePipe, RouterModule],
  templateUrl: './oracle.html',
  styleUrl: './oracle.css'
})
export class OracleComponent implements OnInit, OnDestroy {
  public oracleService = inject(OracleService);
  private router = inject(Router);
  private seo = inject(SeoService);
  private translation = inject(TranslationService);

  constructor() {
    effect(() => {
      this.translation.currentLang();
      const title = this.translation.translate('nav.oracle') || 'AI Oracle Predictions';
      const description = this.translation.translate('seo.oracle.desc');
      this.seo.setMetaTags({
        title,
        description,
        urlPath: this.router.url
      });
    });
  }

  private refreshTimer: number | null = null;

  public readonly items = computed(() => (this.oracleService.data()?.items || []).slice().sort((a, b) => {
    return new Date(a.kickoffUtc).getTime() - new Date(b.kickoffUtc).getTime();
  }));

  public readonly lastUpdated = computed(() => {
    const data = this.oracleService.data();
    return data?.refreshedAtUtc || data?.generatedAtUtc || null;
  });

  ngOnInit() {
    this.refresh();
    if (typeof window !== 'undefined') {
      this.refreshTimer = window.setInterval(() => this.refresh(), getOracleRefreshIntervalMs());
    }
  }

  ngOnDestroy() {
    if (this.refreshTimer != null && typeof window !== 'undefined') {
      window.clearInterval(this.refreshTimer);
    }
  }

  refresh() {
    this.oracleService.fetchNext24h();
  }

  formatUtc(value: string | null): string {
    if (!value) return '-';
    try {
      return new Date(value).toLocaleString();
    } catch {
      return value;
    }
  }

  confidencePercent(score: number | null | undefined): number {
    if (score == null || Number.isNaN(score)) return 0;
    return Math.max(0, Math.min(100, Math.round(score * 100)));
  }

  goTeam(event: MouseEvent, teamId: number) {
    if (!teamId) return;
    event.preventDefault();
    event.stopPropagation();
    this.router.navigate(['/teams', teamId]);
  }
}
