import { Component, OnInit, OnDestroy, inject, computed, signal, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatchService } from '../../services/match';
import { Match } from '../../models/match.model';
import { MatchCardComponent } from '../../components/match-card/match-card';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { UserPreferencesService } from '../../services/user-preferences.service';
import { TranslationService } from '../../services/translation.service';
import { SeoService } from '../../services/seo.service';
import { Router } from '@angular/router';
import { LeagueService } from '../../services/league.service';

interface MatchGroup {
  leagueId: number;
  leagueName: string;
  leagueLogo: string;
  matches: Match[];
}

@Component({
  selector: 'app-matches',
  templateUrl: './matches.html',
  standalone: true,
  imports: [CommonModule, FormsModule, MatchCardComponent, TranslatePipe]
})
export class MatchesComponent implements OnInit, OnDestroy {
  public matchService = inject(MatchService);
  public leagueService = inject(LeagueService);
  private prefs = inject(UserPreferencesService);
  private translation = inject(TranslationService);
  private seo = inject(SeoService);
  private router = inject(Router);

  constructor() {
    effect(() => {
      this.translation.currentLang();
      const title = this.translation.translate('nav.matches');
      const description = this.translation.translate('home.matchday.desc');
      this.seo.setMetaTags({
        title,
        description,
        urlPath: this.router.url
      });
    });
  }
  
  public activeTab: number = 2;
  public customStartDate: string = '';
  public customEndDate: string = '';

  public selectedLeagueId = signal<number | 'ALL'>('ALL');

  public now = signal<number>(Date.now());
  private intervalId: any;
  private signalRUnsubscribe: (() => void) | null = null;

  ngOnInit() {
    if (typeof window !== 'undefined') {
      this.intervalId = setInterval(() => this.now.set(Date.now()), 1000);
    }
    this.leagueService.fetchLeagues();
    
    const today = new Date();
    const startStr = this.formatDate(today);
    const end = new Date(today);
    end.setDate(end.getDate() + 7);
    const endStr = this.formatDate(end);
    this.customStartDate = startStr;
    this.customEndDate = endStr;

    // Restore last filter (retention)
    const saved = this.prefs.getMatchesFilter();
    if (saved) {
      this.activeTab = saved.tab ?? 2;
      this.selectedLeagueId.set(saved.selectedLeagueId ?? 'ALL');
      if (saved.customStartDate) this.customStartDate = saved.customStartDate;
      if (saved.customEndDate) this.customEndDate = saved.customEndDate;
      this.selectTab(this.activeTab, true);
    } else {
      this.selectTab(2);
    }

    this.signalRUnsubscribe = this.matchService.initSignalR((liveMatches) => {
      if (this.activeTab === 0) {
        this.matchService.updateMatchesSignal(liveMatches);
      }
    });
  }

  ngOnDestroy() {
    if (this.intervalId) {
      clearInterval(this.intervalId);
    }
    this.signalRUnsubscribe?.();
  }

  private getUtcBounds(date: Date): { start: string, end: string } {
    const start = new Date(date.getFullYear(), date.getMonth(), date.getDate(), 0, 0, 0, 0);
    const end = new Date(date.getFullYear(), date.getMonth(), date.getDate(), 23, 59, 59, 999);
    return {
      start: start.toISOString(),
      end: end.toISOString()
    };
  }

  private formatDate(d: Date): string {
    const year = d.getFullYear();
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  }

  public selectTab(tabIndex: number, preserveLeague: boolean = false) {
    this.activeTab = tabIndex;
    if (!preserveLeague) this.selectedLeagueId.set('ALL');

    const today = new Date();
    if (tabIndex === 0) {
      this.matchService.fetchLiveMatches();
    } else if (tabIndex === 1) {
      const yesterday = new Date(today);
      yesterday.setDate(yesterday.getDate() - 1);
      const bounds = this.getUtcBounds(yesterday);
      this.matchService.fetchMatches(undefined, bounds.start, bounds.end);
    } else if (tabIndex === 2) {
      const bounds = this.getUtcBounds(today);
      this.matchService.fetchMatches(undefined, bounds.start, bounds.end);
    } else if (tabIndex === 3) {
      const tomorrow = new Date(today);
      tomorrow.setDate(tomorrow.getDate() + 1);
      const bounds = this.getUtcBounds(tomorrow);
      this.matchService.fetchMatches(undefined, bounds.start, bounds.end);
    } else if (tabIndex === 4) {
      this.filterCustomDate();
    }

    this.persistFilter();
  }

  public filterCustomDate() {
    if (!this.customStartDate || !this.customEndDate) return;
    
    const startParts = this.customStartDate.split('-');
    const endParts = this.customEndDate.split('-');
    
    const startDate = new Date(Number(startParts[0]), Number(startParts[1]) - 1, Number(startParts[2]), 0, 0, 0, 0);
    const endDate = new Date(Number(endParts[0]), Number(endParts[1]) - 1, Number(endParts[2]), 23, 59, 59, 999);
    
    this.matchService.fetchMatches(undefined, startDate.toISOString(), endDate.toISOString());
    this.persistFilter();
  }

  public onLeagueChange(val: number | 'ALL') {
    this.selectedLeagueId.set(val);
    this.persistFilter();
  }

  private persistFilter() {
    this.prefs.setMatchesFilter({
      tab: this.activeTab,
      selectedLeagueId: this.selectedLeagueId(),
      customStartDate: this.customStartDate,
      customEndDate: this.customEndDate,
    });
  }

  private groupByLeague(matches: Match[]): MatchGroup[] {
    const groups: { [key: number]: MatchGroup } = {};
    matches.forEach(m => {
      if (!groups[m.leagueId]) {
        groups[m.leagueId] = {
          leagueId: m.leagueId,
          leagueName: m.leagueName || '',
          leagueLogo: m.leagueLogo || '',
          matches: []
        };
      }
      groups[m.leagueId].matches.push(m);
    });
    
    // Get sorted league IDs from LeagueService (already sorted by tier)
    const sortedLeagueIds = this.leagueService.leagues().map(l => Number(l.leagueId));
    
    // Sort groups based on sortedLeagueIds
    return Object.values(groups).sort((a, b) => {
      const indexA = sortedLeagueIds.indexOf(a.leagueId);
      const indexB = sortedLeagueIds.indexOf(b.leagueId);
      
      // If league is not in the list, put it at the end
      if (indexA === -1) return 1;
      if (indexB === -1) return -1;
      
      return indexA - indexB;
    });
  }

  public availableLeagues = computed(() => {
    return this.groupByLeague(this.matchService.matches()).map(g => ({ id: g.leagueId, name: g.leagueName }));
  });

  public filteredMatches = computed(() => {
    const all = this.matchService.matches();
    if (this.selectedLeagueId() === 'ALL') return all;
    return all.filter(m => m.leagueId === Number(this.selectedLeagueId()));
  });

  private readonly LIVE_STATUSES = ['1H', '2H', 'HT', 'ET', 'BT', 'P', 'SUSP', 'INT', 'Live', 'LIVE'];
  private readonly UPCOMING_STATUSES = ['Scheduled', 'NS', 'TBD'];

  public liveGroups = computed(() => {
    if (this.activeTab !== 0 && this.activeTab !== 2) return [];
    const live = this.filteredMatches().filter(m => this.LIVE_STATUSES.includes(m.status));
    return this.groupByLeague(live);
  });

  public upcoming1hGroups = computed(() => {
    if (this.activeTab !== 2) return [];
    const nowTime = this.now();
    const upcoming = this.filteredMatches().filter(m => {
      if (!this.UPCOMING_STATUSES.includes(m.status)) return false;
      const matchTime = new Date(m.date).getTime();
      const diffMinutes = (matchTime - nowTime) / (1000 * 60);
      return diffMinutes > 0 && diffMinutes <= 60;
    });
    return this.groupByLeague(upcoming);
  });

  public otherGroups = computed(() => {
    if (this.activeTab !== 2) return [];
    const nowTime = this.now();
    const others = this.filteredMatches().filter(m => {
      if (this.LIVE_STATUSES.includes(m.status)) return false;
      if (this.UPCOMING_STATUSES.includes(m.status)) {
        const matchTime = new Date(m.date).getTime();
        const diffMinutes = (matchTime - nowTime) / (1000 * 60);
        if (diffMinutes > 0 && diffMinutes <= 60) return false;
      }
      return true;
    });
    return this.groupByLeague(others);
  });

  public regularGroups = computed(() => {
    if (this.activeTab === 2) return [];
    return this.groupByLeague(this.filteredMatches());
  });

  public getCountdown(matchDate: string): string {
    const diff = new Date(matchDate).getTime() - this.now();
    if (diff <= 0) return '00:00';
    const totalSeconds = Math.floor(diff / 1000);
    const m = Math.floor(totalSeconds / 60);
    const s = totalSeconds % 60;
    return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  }
  
  public formatTime(dateStr: string): string {
    const d = new Date(dateStr);
    return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  }

  public formatDateTime(dateStr: string): string {
    const d = new Date(dateStr);
    const time = this.formatTime(dateStr);
    const day = String(d.getDate()).padStart(2, '0');
    const month = String(d.getMonth() + 1).padStart(2, '0');
    return `${time} ${day}/${month}`;
  }
}
