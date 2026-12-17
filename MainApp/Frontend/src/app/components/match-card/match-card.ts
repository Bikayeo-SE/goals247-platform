import { CommonModule } from '@angular/common';
import { Component, Input, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Match } from '../../models/match.model';
import { TranslatePipe } from '../../pipes/translate.pipe';

@Component({
  selector: 'app-match-card',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './match-card.html'
})
export class MatchCardComponent {
  private router = inject(Router);
  @Input({ required: true }) match!: Match;
  @Input() isUpcoming: boolean = false;
  @Input() now: number = Date.now();

  private readonly LIVE_STATUSES = new Set(['1H', '2H', 'HT', 'ET', 'BT', 'P', 'SUSP', 'INT', 'Live', 'LIVE']);
  private readonly SCORE_VISIBLE_STATUSES = new Set(['1H', '2H', 'HT', 'ET', 'BT', 'P', 'SUSP', 'INT', 'Live', 'LIVE', 'FT', 'PEN', 'AET']);

  isLive(status: string): boolean {
    return this.LIVE_STATUSES.has(status);
  }

  isScoreRelevant(status: string): boolean {
    return this.SCORE_VISIBLE_STATUSES.has(status);
  }

  getCountdown(matchDate: string): string {
    const diff = new Date(matchDate).getTime() - this.now;
    if (diff <= 0) return '00:00';
    const totalSeconds = Math.floor(diff / 1000);
    const h = Math.floor(totalSeconds / 3600);
    const m = Math.floor((totalSeconds % 3600) / 60);
    const s = totalSeconds % 60;
    if (h > 0) {
      return `${h.toString().padStart(2, '0')}:${m.toString().padStart(2, '0')}`;
    }
    return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  }

  formatTime(dateStr: string): string {
    const d = new Date(dateStr);
    return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  }

  formatDateTime(dateStr: string): string {
    const d = new Date(dateStr);
    const time = this.formatTime(dateStr);
    const day = String(d.getDate()).padStart(2, '0');
    const month = String(d.getMonth() + 1).padStart(2, '0');
    return `${time} ${day}/${month}`;
  }

  venueText(): string {
    const name = (this.match?.venueName || '').trim();
    const city = (this.match?.venueCity || '').trim();
    if (name && city) return `${name} · ${city}`;
    if (name) return name;
    if (city) return city;
    return '';
  }

  goTeam(event: MouseEvent, teamId: number): void {
    if (!teamId) return;
    event.preventDefault();
    event.stopPropagation();
    this.router.navigate(['/teams', teamId]);
  }
}
