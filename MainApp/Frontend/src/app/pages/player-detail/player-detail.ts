import { Component, OnInit, OnDestroy, inject, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink, Router } from '@angular/router';
import { PlayerService } from '../../services/player.service';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { SeoService } from '../../services/seo.service';
import { TranslationService } from '../../services/translation.service';

@Component({
  selector: 'app-player-detail',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './player-detail.html',
  styleUrl: './player-detail.css'
})
export class PlayerDetailComponent implements OnInit, OnDestroy {
  private route = inject(ActivatedRoute);
  public playerService = inject(PlayerService);
  private seo = inject(SeoService);
  private router = inject(Router);
  private translation = inject(TranslationService);
  
  public activeTab: 'overview' | 'stats' = 'overview';
  private playerId: number = 0;

  constructor() {
    effect(() => {
      const detail = this.playerService.currentPlayerDetail();
      if (detail) {
        const p = detail.player;
        const stats = this.mainStatistic;
        const teamText = stats?.teamName ? this.translation.translateFormat('seo.player.team_text', { team: stats.teamName }) : '';
        const title = this.translation.translateFormat('seo.player.title', { player: p.name });
        const description = this.translation.translateFormat('seo.player.desc', {
          player: p.name,
          teamText,
          age: p.age || 'N/A',
          height: p.height || 'N/A',
          nationality: p.nationality || 'N/A',
        });
        this.seo.setMetaTags({
          title,
          description,
          imageUrl: p.photoUrl || undefined,
          urlPath: this.router.url
        });

        // Set Person structured data
        const playerSchema: Record<string, unknown> = {
          "@context": "https://schema.org",
          "@type": "Person",
          name: p.name,
          description,
          image: p.photoUrl || undefined,
          nationality: p.nationality || undefined,
          height: p.height || undefined,
          url: `https://goals247.net${this.router.url}`
        };

        this.seo.setStructuredData(playerSchema);
      }
    });
  }

  ngOnInit() {
    this.route.params.subscribe(params => {
      this.playerId = Number(params['id']);
      if (this.playerId) {
        this.playerService.fetchPlayerDetail(this.playerId);
      }
    });
  }

  ngOnDestroy() {
    this.playerService.currentPlayerDetail.set(null);
  }

  selectTab(tab: 'overview' | 'stats') {
    this.activeTab = tab;
  }

  get mainStatistic() {
    const detail = this.playerService.currentPlayerDetail();
    if (!detail || !detail.player.statistics || detail.player.statistics.length === 0) return null;
    // Just take the first one (most recent/primary league) for the hero section
    return detail.player.statistics[0];
  }

  public getPositionKey(pos: string): string {
    if (!pos) return '';
    return `position.${pos.toUpperCase()}`;
  }
}
