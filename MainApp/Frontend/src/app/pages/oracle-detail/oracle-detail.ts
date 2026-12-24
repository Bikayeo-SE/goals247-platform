import { Component, OnDestroy, OnInit, inject, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterModule, Router } from '@angular/router';
import { OracleService } from '../../services/oracle.service';
import { OracleFixtureDetail, OracleScoreline } from '../../models/oracle.model';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { getOracleRefreshIntervalMs } from '../../services/runtime-config';
import { SeoService } from '../../services/seo.service';
import { TranslationService } from '../../services/translation.service';

@Component({
  selector: 'app-oracle-detail',
  standalone: true,
  imports: [CommonModule, RouterModule, TranslatePipe],
  templateUrl: './oracle-detail.html',
  styleUrl: './oracle-detail.css'
})
export class OracleDetailComponent implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  public oracleService = inject(OracleService);
  private seo = inject(SeoService);
  private translationService = inject(TranslationService);
  private router = inject(Router);

  constructor() {
    effect(() => {
      this.translationService.currentLang();
      if (this.detail) {
        this.updateSeoTags(this.detail);
      }
    });
  }

  public fixtureId: number | null = null;
  public loading = true;
  public error: string | null = null;
  public detail: OracleFixtureDetail | null = null;

  private refreshTimer: number | null = null;

  ngOnInit() {
    const raw = this.route.snapshot.paramMap.get('fixtureId');
    this.fixtureId = raw ? Number(raw) : null;
    this.refresh();
    if (typeof window !== 'undefined') {
      this.refreshTimer = window.setInterval(() => this.refresh(), getOracleRefreshIntervalMs());
    }
  }

  ngOnDestroy() {
    if (this.refreshTimer != null && typeof window !== 'undefined') window.clearInterval(this.refreshTimer);
  }

  refresh() {
    if (this.fixtureId == null || Number.isNaN(this.fixtureId)) return;
    this.loading = true;
    this.error = null;

    this.oracleService.getFixtureDetail(this.fixtureId).subscribe({
      next: (data) => {
        this.detail = data;
        this.loading = false;
        this.updateSeoTags(data);
      },
      error: () => {
        this.error = 'Failed to load oracle detail';
        this.loading = false;
      }
    });
  }

  private updateSeoTags(detail: OracleFixtureDetail | null) {
    if (!detail || !detail.overview) return;
    const title = this.translationService.translateFormat('seo.oracle_detail.title', {
      home: detail.overview.homeTeamName,
      away: detail.overview.awayTeamName,
    });
    const description = this.translationService.translateFormat('seo.oracle_detail.desc', {
      home: detail.overview.homeTeamName,
      away: detail.overview.awayTeamName,
      advice: detail.overview.advice || this.translationService.translate('oracle.unknown') || 'N/A',
    });
    this.seo.setMetaTags({
      title,
      description,
      urlPath: this.router.url
    });
  }

  formatUtc(value: string | null | undefined): string {
    if (!value) return '-';
    try {
      return new Date(value).toLocaleString();
    } catch {
      return value;
    }
  }

  percent(value: number | null | undefined): number {
    if (value == null || Number.isNaN(value)) return 0;
    return Math.max(0, Math.min(100, Math.round(value * 100)));
  }

  scoreLabel(score: OracleScoreline | null | undefined): string {
    if (!score) return '-';
    return `${score.home}:${score.away}`;
  }

  topScore(list: OracleScoreline[] | null | undefined): OracleScoreline | null {
    if (!list || list.length === 0) return null;
    return list[0];
  }
}

