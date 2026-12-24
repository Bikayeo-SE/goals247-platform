import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatchCardComponent } from '../../../components/match-card/match-card';
import { Match } from '../../../models/match.model';
import { MatchService } from '../../../services/match';
import { WorldCupContextService } from '../../../services/world-cup-context.service';
import { SeoService } from '../../../services/seo.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { WorldCupApiService } from '../../../services/world-cup-api.service';

interface DateGroup {
  dateKey: string;
  label: string;
  matches: Match[];
}

@Component({
  selector: 'app-world-cup-schedule',
  standalone: true,
  imports: [CommonModule, FormsModule, MatchCardComponent, TranslatePipe],
  templateUrl: './world-cup-schedule.html'
})
export class WorldCupScheduleComponent implements OnInit, OnDestroy {
  public wc = inject(WorldCupContextService);
  public worldCupApi = inject(WorldCupApiService);
  public matchService = inject(MatchService);
  private seo = inject(SeoService);

  public now = signal<number>(Date.now());
  private intervalId: any;
  private signalRUnsubscribe: (() => void) | null = null;

  public loading = signal<boolean>(false);
  public error = signal<string | null>(null);

  public startDate = '';
  public endDate = '';
  public selectedRound = signal<string>('');
  public selectedGroup = signal<string>('');
  public selectedTeamId = signal<number>(0);

  private readonly matchesSignal = signal<Match[]>([]);

  public leagueIdNumber = computed(() => Number(this.wc.leagueId() ?? 0));

  public filteredMatches = computed(() => {
    const round = this.selectedRound().trim().toLowerCase();
    const group = this.selectedGroup().trim().toLowerCase();
    const teamId = this.selectedTeamId();
    const matches = this.matchesSignal();
    
    return matches.filter(m => {
      const matchRound = (m.round ?? '').toLowerCase();
      const matchGroup = (m.group ?? '').toLowerCase();
      
      if (round && !matchRound.includes(round)) return false;
      if (group && matchGroup !== group) return false;
      if (teamId && m.homeTeamId !== teamId && m.awayTeamId !== teamId) return false;
      
      return true;
    });
  });

  public availableRounds = computed(() => {
    const set = new Set<string>();
    for (const m of this.matchesSignal()) {
      const r = (m.round ?? '').trim();
      if (r) set.add(r);
    }
    return Array.from(set).sort((a, b) => a.localeCompare(b));
  });

  public availableGroups = computed(() => {
    const set = new Set<string>();
    for (const m of this.matchesSignal()) {
      const g = (m.group ?? '').trim();
      if (g) set.add(g);
    }
    return Array.from(set).sort((a, b) => a.localeCompare(b));
  });

  public availableTeams = computed(() => {
    const group = this.selectedGroup().trim().toLowerCase();
    const map = new Map<number, { id: number; name: string }>();
    
    for (const m of this.matchesSignal()) {
      const matchGroup = (m.group ?? '').toLowerCase();
      if (group && matchGroup !== group) continue;
      
      if (m.homeTeamId && m.homeTeamName && m.homeTeamName !== 'Unknown Team') {
        map.set(m.homeTeamId, { id: m.homeTeamId, name: m.homeTeamName });
      }
      if (m.awayTeamId && m.awayTeamName && m.awayTeamName !== 'Unknown Team') {
        map.set(m.awayTeamId, { id: m.awayTeamId, name: m.awayTeamName });
      }
    }
    
    return Array.from(map.values()).sort((a, b) => a.name.localeCompare(b.name));
  });

  public onGroupChange(g: string) {
    this.selectedGroup.set(g);
    this.selectedTeamId.set(0); // Reset team when group changes
  }

  public groups = computed<DateGroup[]>(() => this.groupByDate(this.filteredMatches()));

  constructor() {
    effect(
      () => {
        const leagueId = Number(this.wc.leagueId() ?? 0);
        const season = this.wc.season();
        if (!leagueId || !season) return;
        this.applyFilter();
      }
    );
  }

  ngOnInit() {
    // Set SEO Meta Tags
    this.seo.setMetaTags({
      title: 'World Cup 2026 Schedule - Match Fixtures & Results',
      description: 'Browse World Cup 2026 match schedule by date, round and group. Filter fixtures, view team schedules and live match updates.',
      keywords: 'World Cup schedule, football fixtures, match schedule, World Cup 2026, international football, football timetable',
      urlPath: '/world-cup/schedule'
    });

    if (typeof window !== 'undefined') {
      this.intervalId = setInterval(() => this.now.set(Date.now()), 1000);
    }

    const today = new Date();
    const s = this.formatDate(today);
    this.startDate = s;
    this.endDate = s;

    this.signalRUnsubscribe = this.matchService.initSignalR((liveMatches) => {
      const leagueId = Number(this.wc.leagueId() ?? 0);
      if (!leagueId) return;

      const current = this.matchesSignal();
      if (current.length === 0) return;

      const updates = (liveMatches || []).filter(m => m.leagueId === leagueId);
      if (updates.length === 0) return;

      const merged = this.reconcileFixturesById(current, updates);
      if (merged === current) return;
      this.matchesSignal.set(merged);
    });
  }

  ngOnDestroy() {
    if (this.intervalId) clearInterval(this.intervalId);
    if (this.signalRUnsubscribe) this.signalRUnsubscribe();
  }

  applyFilter() {
    const leagueId = Number(this.wc.leagueId() ?? 0);
    const season = this.wc.season();
    if (!leagueId || !season) return;

    // Fetch the entire schedule for the selected season year
    const start = new Date(season, 0, 1, 0, 0, 0, 0);
    const end = new Date(season, 11, 31, 23, 59, 59, 999);

    this.loading.set(true);
    this.error.set(null);

    this.worldCupApi
      .getOverview({
        leagueId,
        season,
        startDate: start.toISOString(),
        endDate: end.toISOString(),
        fixturesLimit: 1000
      })
      .subscribe({
        next: (data) => {
          let fixtures = data.fixtures ?? [];
          
          // Map groups from standings if API-Football returns null for group
          if (data.standings?.rankings?.length) {
            const teamToGroup = new Map<number, string>();
            for (const rank of data.standings.rankings) {
              if (rank.group) {
                teamToGroup.set(rank.teamId, rank.group);
              }
            }
            
            fixtures = fixtures.map(f => {
              const hGroup = teamToGroup.get(f.homeTeamId);
              const aGroup = teamToGroup.get(f.awayTeamId);
              
              // Map from standings if both teams belong to the same group
              if (hGroup && aGroup && hGroup === aGroup) {
                return { ...f, group: hGroup, round: f.round || 'Group Stage' };
              }
              
              // Fallback to API group but ignore erroneous 'STAGE' value
              if (f.group && f.group.toUpperCase() !== 'STAGE') {
                return f;
              }

              // Return without group if we couldn't resolve a valid one
              return { ...f, group: null };
            });
          }

          this.matchesSignal.set(fixtures);
          this.selectedRound.set('');
          this.selectedGroup.set('');
          this.loading.set(false);
        },
        error: (err) => {
          console.error('Error fetching World Cup schedule:', err);
          this.error.set('Failed to load schedule');
          this.matchesSignal.set([]);
          this.loading.set(false);
        }
      });
  }

  isUpcoming(match: Match): boolean {
    const diff = new Date(match.date).getTime() - this.now();
    return diff > 0 && diff <= 60 * 60 * 1000;
  }

  private groupByDate(matches: Match[]): DateGroup[] {
    const byKey: Record<string, Match[]> = {};

    for (const m of matches) {
      const key = this.toLocalDateKey(m.date);
      if (!byKey[key]) byKey[key] = [];
      byKey[key].push(m);
    }

    return Object.entries(byKey)
      .map(([key, list]) => ({
        dateKey: key,
        label: this.formatDateLabel(key),
        matches: list.sort((a, b) => new Date(a.date).getTime() - new Date(b.date).getTime())
      }))
      .sort((a, b) => a.dateKey.localeCompare(b.dateKey));
  }

  private toLocalDateKey(dateStr: string): string {
    const d = new Date(dateStr);
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${day}`;
  }

  private formatDateLabel(key: string): string {
    const [y, m, d] = key.split('-').map(Number);
    const dt = new Date(y, m - 1, d);
    return dt.toLocaleDateString(undefined, { weekday: 'short', day: '2-digit', month: 'short' });
  }

  private formatDate(d: Date): string {
    const year = d.getFullYear();
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  }

  private reconcileFixturesById(existing: Match[], updates: Match[]): Match[] {
    const byId = new Map<number, Match>();
    for (const m of updates) byId.set(m.id, m);

    let changed = false;
    const merged = existing.map((m) => {
      const updated = byId.get(m.id);
      if (!updated) return m;
      changed = true;
      return updated;
    });

    return changed ? merged : existing;
  }
}
