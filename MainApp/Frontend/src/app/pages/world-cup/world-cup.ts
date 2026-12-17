import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { LeagueService } from '../../services/league.service';
import { WorldCupContextService } from '../../services/world-cup-context.service';
import { TranslatePipe } from '../../pipes/translate.pipe';

@Component({
  selector: 'app-world-cup',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, RouterLinkActive, RouterOutlet, TranslatePipe],
  templateUrl: './world-cup.html',
  styleUrl: './world-cup.css',
  providers: [WorldCupContextService]
})
export class WorldCupComponent implements OnInit {
  public leagueService = inject(LeagueService);
  public wc = inject(WorldCupContextService);

  public worldCupLeagues = computed(() => {
    const leagues = this.leagueService.leagues();
    const scored = leagues
      .map(l => ({ league: l, score: this.score(l.name) }))
      .filter(x => x.score > 0)
      .sort((a, b) => {
        // First sort by score (descending)
        const scoreDiff = b.score - a.score;
        if (scoreDiff !== 0) return scoreDiff;
        // Then sort by tier (ascending)
        return a.league.tier - b.league.tier;
      })
      .map(x => x.league);

    return scored.length > 0 ? scored : leagues;
  });

  public selectedLeagueId = computed(() => this.wc.leagueId() ?? '');
  public selectedSeason = computed(() => this.wc.season());
  public selectedLeague = computed(() => this.wc.league());

  ngOnInit() {
    this.wc.init();
  }

  onLeagueChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    if (target.value) {
      this.wc.setLeague(target.value);
    }
  }

  onSeasonChange(event: Event) {
    const target = event.target as HTMLSelectElement;
    const season = Number(target.value);
    if (season) {
      this.wc.setSeason(season);
    }
  }

  private score(name: string): number {
    const n = name.toLowerCase();
    if (n.includes('world cup')) return 100;
    if (n.includes('fifa') && n.includes('cup')) return 80;
    if (n.includes('wc')) return 10;
    return 0;
  }
}

