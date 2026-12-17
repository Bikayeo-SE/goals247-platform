import { CommonModule } from '@angular/common';
import { Component, OnInit, effect, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TeamService } from '../../../services/team.service';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';

@Component({
  selector: 'app-world-cup-teams',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  templateUrl: './world-cup-teams.html'
})
export class WorldCupTeamsComponent implements OnInit {
  public wc = inject(WorldCupContextService);
  public teamService = inject(TeamService);
  private seo = inject(SeoService);

  public searchTerm = '';

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.teamService.fetchTeams(leagueId, season, this.searchTerm);
      }
    );
  }

  ngOnInit() {
    this.seo.setMetaTags({
      title: 'World Cup 2026 Teams - Browse All Participating Teams',
      description: 'Browse all World Cup 2026 teams and their players. View team profiles, squad information and player statistics.',
      keywords: 'World Cup teams, football teams, World Cup 2026, international football teams, squad lists',
      urlPath: '/world-cup/teams'
    });
  }

  search() {
    const leagueId = Number(this.wc.leagueId() ?? 0);
    const season = this.wc.season();
    if (!leagueId || !season) return;
    this.teamService.fetchTeams(leagueId, season, this.searchTerm);
  }
}

