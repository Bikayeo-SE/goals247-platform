import { Component, OnInit, OnDestroy, AfterViewInit, inject, ChangeDetectorRef, signal, ElementRef, ViewChild, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterModule, Router } from '@angular/router';
import { Subject } from 'rxjs';
import { takeUntil } from 'rxjs/operators';
import { Match } from '../../models/match.model';
import { MatchService } from '../../services/match';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { TranslationService } from '../../services/translation.service';
import { MatchCardComponent } from '../../components/match-card/match-card';
import { OddsSourcesModalComponent } from '../../components/odds-sources-modal/odds-sources-modal';
import { SeoService } from '../../services/seo.service';

interface MatchEvent {
  time: number;
  extraTime?: number;
  teamId: number;
  playerId: number;
  playerName: string;
  assistId?: number;
  assistName?: string;
  type: string;
  detail: string;
  comments?: string;
}

interface MatchLineupPlayer {
  playerId: number;
  name: string;
  number: number;
  position: string;
}

interface TeamLineup {
  teamId: number;
  formation: string;
  startingXI: MatchLineupPlayer[];
  substitutes: MatchLineupPlayer[];
  coachId: number;
  coachName: string;
}

interface MatchDetails {
  fixtureId: number;
  events: MatchEvent[];
  lineups: {
    home: TeamLineup;
    away: TeamLineup;
  };
  statistics: {
    teamId: number;
    type: string;
    value: string;
  }[];
}

type DetailTab = 'Timeline' | 'Lineups' | 'Stats' | 'H2H' | 'Odds' | 'Prediction';

type OddsCategoryKey =
  | 'all'
  | 'totals'
  | 'score'
  | 'result'
  | 'corners'
  | 'cards'
  | 'players'
  | 'other';

interface OddsValue {
  value: string;
  odd: string;
}

interface OddsBet {
  name: string;
  values: OddsValue[];
}

interface OddsBookmaker {
  name: string;
  bets: OddsBet[];
}

interface OddsOffer {
  bookmaker: string;
  odd: number | null;
  oddRaw: string;
}

interface OddsValueGroup {
  value: string;
  offers: OddsOffer[];
  bestOdd: number | null;
  bestOddRaw: string | null;
}

interface OddsBetGroup {
  betName: string;
  category: OddsCategoryKey;
  values: OddsValueGroup[];
}

@Component({
  selector: 'app-match-detail',
  templateUrl: './match-detail.html',
  standalone: true,
  imports: [CommonModule, TranslatePipe, RouterModule, MatchCardComponent, OddsSourcesModalComponent]
})
export class MatchDetailComponent implements OnInit, OnDestroy, AfterViewInit {
  private route = inject(ActivatedRoute);
  private cdr = inject(ChangeDetectorRef);
  public matchService = inject(MatchService);
  public translationService = inject(TranslationService);
  private seo = inject(SeoService);
  private router = inject(Router);
  private destroy$ = new Subject<void>();

  public matchId: string | null = null;
  public match: Match | undefined;

  constructor() {
    effect(() => {
      this.translationService.currentLang();
      if (this.match) {
        this.updateSeoTags(this.match);
      }
    });
  }
  
  public details: MatchDetails | undefined;
  public odds: any | undefined;
  public prediction: any | undefined;
  public h2h: Match[] | undefined;

  // Player lookup (for odds markets like Goal Scorer / Assists)
  private playerIdByName = new Map<string, number>();

  // Odds view-model (grouped by bet.name across bookmakers, then categorized into tabs)
  public oddsCategory: OddsCategoryKey = 'all';
  public oddsCategories: { key: OddsCategoryKey; labelKey: string; count: number }[] = [];
  public oddsGroups: OddsBetGroup[] = [];

  // Odds UI helpers (sticky + horizontal scroll buttons)
  public oddsCatStickyTop = signal<string>('var(--sticky-top-offset)');
  public canScrollOddsLeft = signal<boolean>(false);
  public canScrollOddsRight = signal<boolean>(false);

  // Odds sources modal
  public oddsSourcesOpen = signal<boolean>(false);
  public oddsSourcesCtx = signal<null | { betName: string; value: string; offers: OddsOffer[]; bestOddRaw: string | null }>(null);

  @ViewChild('detailTabsBar') detailTabsBar?: ElementRef<HTMLElement>;
  @ViewChild('oddsCatScroller') oddsCatScroller?: ElementRef<HTMLElement>;

  private oddsResizeObs?: ResizeObserver;
  
  public activeTab: DetailTab = 'Timeline';
  public tabs: DetailTab[] = ['Timeline', 'Lineups', 'Stats', 'H2H', 'Prediction', 'Odds'];
  public readonly tabLabelKeys: Record<DetailTab, string> = {
    Timeline: 'match.timeline',
    Lineups: 'match.lineups',
    Stats: 'match.stats',
    H2H: 'match.h2h',
    Prediction: 'match.prediction',
    Odds: 'match.odds'
  };
  public loading = true;
  private realtimeUnsub: (() => void) | null = null;

  public scoreBump = signal(false);
  private lastScoreKey: string | null = null;
  
  public formatDateTime(dateStr: string): string {
    const d = new Date(dateStr);
    const day = String(d.getDate()).padStart(2, '0');
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const year = d.getFullYear();
    const hours = String(d.getHours()).padStart(2, '0');
    const mins = String(d.getMinutes()).padStart(2, '0');
    return `${hours}:${mins} - ${day}/${month}/${year}`;
  }

  public getPositionKey(pos: string): string {
    if (!pos) return '';
    return `position.${pos.toUpperCase()}`;
  }

  ngOnInit() {
    this.route.paramMap.pipe(takeUntil(this.destroy$)).subscribe(params => {
      this.matchId = params.get('id');
      if (this.matchId) {
        this.loadMatchDetails();
        this.setupRealtime();
      }
    });
  }

  ngAfterViewInit() {
    this.updateOddsStickyTop();
    this.updateOddsCatScrollState();

    if (typeof ResizeObserver !== 'undefined') {
      this.oddsResizeObs = new ResizeObserver(() => {
        this.updateOddsStickyTop();
        this.updateOddsCatScrollState();
      });
      if (this.detailTabsBar?.nativeElement) this.oddsResizeObs.observe(this.detailTabsBar.nativeElement);
      if (this.oddsCatScroller?.nativeElement) this.oddsResizeObs.observe(this.oddsCatScroller.nativeElement);
    }
  }

  ngOnDestroy() {
    this.destroy$.next();
    this.destroy$.complete();

    if (this.realtimeUnsub) {
      this.realtimeUnsub();
      this.realtimeUnsub = null;
    }
    const fixtureId = Number(this.matchId ?? 0);
    if (fixtureId > 0) {
      // best-effort
      this.matchService.unsubscribeFixture(fixtureId).catch(() => void 0);
    }

    this.oddsResizeObs?.disconnect();
    this.oddsResizeObs = undefined;
  }

  setTab(tab: DetailTab) {
    this.activeTab = tab;
  }

  openOddsSources(g: OddsBetGroup, v: OddsValueGroup) {
    this.oddsSourcesCtx.set({
      betName: g.betName,
      value: v.value,
      offers: v.offers,
      bestOddRaw: v.bestOddRaw
    });
    this.oddsSourcesOpen.set(true);
  }

  closeOddsSources() {
    this.oddsSourcesOpen.set(false);
  }

  oddsSourcesBetTitle(): string {
    const ctx = this.oddsSourcesCtx();
    if (!ctx) return '';
    const maybeKey = this.getOddsNameKey(ctx.betName);
    return this.translationService.translate(maybeKey);
  }

  oddsSourcesValueTitle(): string {
    const ctx = this.oddsSourcesCtx();
    if (!ctx) return '';
    return this.formatOddsValue(ctx.value, this.translationService);
  }

  oddsSourcesOffers(): OddsOffer[] {
    return this.oddsSourcesCtx()?.offers ?? [];
  }

  oddsSourcesBestOddRaw(): string | null {
    return this.oddsSourcesCtx()?.bestOddRaw ?? null;
  }

  onOddsCatScroll() {
    this.updateOddsCatScrollState();
  }

  scrollOddsCats(dir: 'left' | 'right') {
    const el = this.oddsCatScroller?.nativeElement;
    if (!el) return;
    el.scrollBy({ left: dir === 'left' ? -260 : 260, behavior: 'smooth' });
    // best-effort update after animation
    setTimeout(() => this.updateOddsCatScrollState(), 250);
  }

  private updateOddsStickyTop() {
    const h = this.detailTabsBar?.nativeElement?.getBoundingClientRect()?.height ?? 0;
    if (h > 0) {
      this.oddsCatStickyTop.set(`calc(var(--sticky-top-offset) + ${Math.round(h)}px)`);
    } else {
      this.oddsCatStickyTop.set('var(--sticky-top-offset)');
    }
  }

  private updateOddsCatScrollState() {
    const el = this.oddsCatScroller?.nativeElement;
    if (!el) {
      this.canScrollOddsLeft.set(false);
      this.canScrollOddsRight.set(false);
      return;
    }
    const left = el.scrollLeft;
    const max = el.scrollWidth - el.clientWidth;
    this.canScrollOddsLeft.set(left > 4);
    this.canScrollOddsRight.set(left < max - 4);
  }

  setOddsCategory(key: OddsCategoryKey) {
    this.oddsCategory = key;
    // reset scroll buttons state after filtering
    setTimeout(() => this.updateOddsCatScrollState(), 0);
  }

  visibleOddsGroups(): OddsBetGroup[] {
    if (this.oddsCategory === 'all') return this.oddsGroups;
    return this.oddsGroups.filter(g => g.category === this.oddsCategory);
  }

  private rebuildOddsView() {
    const bookmakers = this.normalizeOddsBookmakers(this.odds);
    if (!bookmakers.length) {
      this.oddsGroups = [];
      this.oddsCategories = [{ key: 'all', labelKey: 'match.odds.category.all', count: 0 }];
      this.oddsCategory = 'all';
      return;
    }

    // Group by bet name across all bookmakers
    const betMap = new Map<string, { category: OddsCategoryKey; values: Map<string, OddsOffer[]> }>();

    for (const bm of bookmakers) {
      const bmName = bm.name || '';
      for (const bet of bm.bets || []) {
        const betName = bet.name || '';
        if (!betName) continue;

        const category = this.categorizeOddsBet(betName);
        if (!betMap.has(betName)) {
          betMap.set(betName, { category, values: new Map<string, OddsOffer[]>() });
        }

        const entry = betMap.get(betName)!;
        // Prefer a more specific category if we previously classified as 'other'
        if (entry.category === 'other' && category !== 'other') entry.category = category;

        for (const v of bet.values || []) {
          const valueLabel = v.value ?? '';
          const oddRaw = v.odd ?? '';
          const offer: OddsOffer = {
            bookmaker: bmName,
            odd: this.parseOdd(oddRaw),
            oddRaw
          };

          if (!entry.values.has(valueLabel)) entry.values.set(valueLabel, []);
          entry.values.get(valueLabel)!.push(offer);
        }
      }
    }

    const groups: OddsBetGroup[] = [];
    for (const [betName, entry] of betMap.entries()) {
      const valueGroups: OddsValueGroup[] = [];
      for (const [value, offers] of entry.values.entries()) {
        // sort offers by odd desc (best first), unknown odds last
        const sorted = [...offers].sort((a, b) => {
          const ao = a.odd ?? -1;
          const bo = b.odd ?? -1;
          return bo - ao;
        });
        const best = sorted.find(o => o.odd !== null) ?? null;
        valueGroups.push({
          value,
          offers: sorted,
          bestOdd: best?.odd ?? null,
          bestOddRaw: best?.oddRaw ?? null
        });
      }

      // Sort value groups: bestOdd desc, then value label
      valueGroups.sort((a, b) => {
        const ao = a.bestOdd ?? -1;
        const bo = b.bestOdd ?? -1;
        if (ao !== bo) return bo - ao;
        return (a.value || '').localeCompare(b.value || '');
      });

      groups.push({ betName, category: entry.category, values: valueGroups });
    }

    // Stable sort: category then bet name
    const categoryOrder: OddsCategoryKey[] = [
      'result',
      'totals',
      'score',
      'corners',
      'cards',
      'players',
      'other'
    ];
    groups.sort((a, b) => {
      const ai = categoryOrder.indexOf(a.category);
      const bi = categoryOrder.indexOf(b.category);
      if (ai !== bi) return ai - bi;
      return a.betName.localeCompare(b.betName);
    });

    this.oddsGroups = groups;
    this.oddsCategories = this.buildOddsCategories(groups);
    if (!this.oddsCategories.some(c => c.key === this.oddsCategory)) {
      this.oddsCategory = 'all';
    }
  }

  private buildOddsCategories(groups: OddsBetGroup[]) {
    const labelKeyByCat: Record<OddsCategoryKey, string> = {
      all: 'match.odds.category.all',
      result: 'match.odds.category.result',
      totals: 'match.odds.category.totals',
      score: 'match.odds.category.score',
      corners: 'match.odds.category.corners',
      cards: 'match.odds.category.cards',
      players: 'match.odds.category.players',
      other: 'match.odds.category.other'
    };

    const counts = new Map<OddsCategoryKey, number>();
    for (const g of groups) counts.set(g.category, (counts.get(g.category) ?? 0) + 1);

    const result: { key: OddsCategoryKey; labelKey: string; count: number }[] = [
      { key: 'all', labelKey: labelKeyByCat.all, count: groups.length }
    ];

    const order: OddsCategoryKey[] = ['result', 'totals', 'score', 'corners', 'cards', 'players', 'other'];
    for (const key of order) {
      const count = counts.get(key) ?? 0;
      if (count > 0) result.push({ key, labelKey: labelKeyByCat[key], count });
    }
    return result;
  }

  private normalizeOddsBookmakers(payload: any): OddsBookmaker[] {
    if (!payload) return [];

    // Common shapes:
    // 1) { bookmakers: [...] }
    // 2) { value: { bookmakers: [...] } }
    // 3) "" (empty string)
    const bookmakers = payload.bookmakers ?? payload.value?.bookmakers ?? [];
    if (!Array.isArray(bookmakers)) return [];
    return bookmakers as OddsBookmaker[];
  }

  private parseOdd(raw: string): number | null {
    if (!raw) return null;
    const n = Number(raw);
    return Number.isFinite(n) ? n : null;
  }

  private categorizeOddsBet(betName: string): OddsCategoryKey {
    const n = (betName || '').toLowerCase();

    // 1) Match result group (by team / outcome)
    if (/(match winner|1x2|double chance|draw no bet|home\/away|handicap result|european handicap|asian handicap|ht\/ft|result\/both teams score|results\/both teams score|result\/total goals)/.test(n)) {
      return 'result';
    }

    // 2) Over/Under
    if (/(over\/under|goals over\/under|goal line|total goals|total - home|total - away|total -|cards over\/under|yellow over\/under|corners over\/under|total corners)/.test(n)) {
      return 'totals';
    }

    // 3) Score
    if (/(exact score|correct score|exact goals number|winning margin|clean sheet|win to nil)/.test(n)) {
      return 'score';
    }

    // 4) Corners
    if (/(corners)/.test(n)) {
      return 'corners';
    }

    // 5) Cards (cards/yellow/red)
    if (/(cards|yellow|red card)/.test(n)) {
      return 'cards';
    }

    // 6) Players (scorers/assists/own goal + player props)
    if (/(goal scorer|goalscorer|player assists|own goal|(^|\s)player\s|home player|away player|player shots|player fouls|player points|to be booked|goalkeeper saves)/.test(n)) {
      return 'players';
    }

    return 'other';
  }

  private normalizePersonName(name: string): string {
    return (name || '')
      .trim()
      .toLowerCase()
      .replace(/\s+/g, ' ')
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '');
  }

  private rebuildPlayerLookup() {
    this.playerIdByName.clear();
    const lineups = this.details?.lineups;
    if (!lineups) return;

    const addMany = (arr: any[] | undefined) => {
      if (!Array.isArray(arr)) return;
      for (const p of arr) {
        const id = Number(p?.playerId) || 0;
        const nm = String(p?.name || '').trim();
        if (id <= 0 || !nm) continue;
        this.playerIdByName.set(this.normalizePersonName(nm), id);
      }
    };

    addMany(lineups.home?.startingXI);
    addMany(lineups.home?.substitutes);
    addMany(lineups.away?.startingXI);
    addMany(lineups.away?.substitutes);
  }

  isRtgBet(betName: string): boolean {
    const n = (betName || '').trim().toLowerCase();
    return n === 'rtg_h1' || n === 'rtg' || n.startsWith('rtg ');
  }

  isNoGoalscorer(value: string): boolean {
    return this.normalizePersonName(value) === 'no goalscorer';
  }

  playerIdForOddsValue(value: string): number | null {
    if (!value) return null;
    if (this.isNoGoalscorer(value)) return null;
    const cleaned = value.replace(/\(.*?\)/g, '').trim();
    const key = this.normalizePersonName(cleaned);
    return this.playerIdByName.get(key) ?? null;
  }

  playerAvatarById(id: number): string {
    return `https://media.api-sports.io/football/players/${id}.png`;
  }

  playerMonogram(name: string): string {
    const cleaned = (name || '').trim();
    if (!cleaned) return '?';
    const parts = cleaned.split(/\s+/).filter(Boolean);
    const a = parts[0]?.[0] ?? '?';
    const b = (parts[1]?.[0] ?? parts[0]?.[1] ?? '').toString();
    return (a + b).toUpperCase();
  }

  public h2hStats = { homeWins: 0, draws: 0, awayWins: 0, homePercent: 0, drawPercent: 0, awayPercent: 0, total: 0 };

  loadMatchDetails() {
    const matches = this.matchService.matches();
    this.match = matches.find(m => m.id.toString() === this.matchId);
    if (this.match) {
      this.loading = false;
      this.loadH2H(this.match.homeTeamId, this.match.awayTeamId);
      this.updateSeoTags(this.match);
    }

    // Handle a match that is missing from state (page reload)
    if (!this.match) {
      this.loading = true;
      this.matchService.getMatchById(this.matchId!).subscribe({
        next: (data) => {
          this.match = data;
          this.loading = false;
          this.loadH2H(this.match.homeTeamId, this.match.awayTeamId);
          this.updateSeoTags(this.match);
          this.cdr.detectChanges();
        },
        error: () => {
          this.loading = false;
          this.cdr.detectChanges();
        }
      });
    }

    // Fetch Details (Events, Lineups, Stats)
    this.matchService.getMatchDetails(this.matchId!).subscribe({
      next: (data) => {
        this.details = data;
        this.rebuildPlayerLookup();
        // loading = false is not set here because it depends on the match request (the UI only renders when !loading && match)
        this.cdr.detectChanges();
      },
      error: () => console.log('Failed to load details')
    });

    // Fetch Odds
    this.matchService.getMatchOdds(this.matchId!).subscribe({
      next: (data) => {
        this.odds = data;
        this.rebuildOddsView();
        this.cdr.detectChanges();
      },
      error: () => console.log('No initial odds')
    });

    // Fetch Prediction
    this.matchService.getMatchPrediction(this.matchId!).subscribe({
      next: (data) => {
        this.prediction = data;
        this.cdr.detectChanges();
      },
      error: () => console.log('No prediction')
    });
  }

  private setupRealtime() {
    const fixtureId = Number(this.matchId ?? 0);
    if (!fixtureId) return;

    // Register listener first
    if (!this.realtimeUnsub) {
      this.realtimeUnsub = this.matchService.initFixtureDetailRealtime((id, payload) => {
        if (id !== fixtureId) return;
        const p = payload || {};
        if (p.fixture) {
          const next: Match = p.fixture;
          const prevKey = this.lastScoreKey ?? (this.match ? `${this.match.homeScore ?? '-'}:${this.match.awayScore ?? '-'}` : null);
          const nextKey = `${next.homeScore ?? '-'}:${next.awayScore ?? '-'}`;
          this.match = next;
          this.lastScoreKey = nextKey;
          this.updateSeoTags(this.match);

          if (prevKey && prevKey !== nextKey) {
            this.scoreBump.set(true);
            setTimeout(() => this.scoreBump.set(false), 650);
          }
        }
        if (p.details) {
          this.details = p.details;
          this.rebuildPlayerLookup();
        }
        if (p.odds !== undefined) this.odds = p.odds;
        if (p.prediction !== undefined) this.prediction = p.prediction;

        const h2h = p.h2H ?? p.h2h ?? p.H2H ?? p.H2h; // defensive
        if (h2h && h2h.fixtures) {
          this.h2h = (h2h.fixtures || []).sort((a: any, b: any) => new Date(b.date).getTime() - new Date(a.date).getTime());
          this.calculateH2HStats();
        }

        this.cdr.detectChanges();
      });
    }

    // Subscribe fixture on hub
    this.matchService.subscribeFixture(fixtureId).catch(() => void 0);
  }

  loadH2H(homeTeamId: number, awayTeamId: number) {
    this.matchService.getMatchH2H(homeTeamId, awayTeamId).subscribe({
      next: (data) => {
        if (data && data.fixtures) {
          this.h2h = data.fixtures.sort((a: any, b: any) => new Date(b.date).getTime() - new Date(a.date).getTime());
          this.calculateH2HStats();
        }
        this.cdr.detectChanges();
      },
      error: () => console.log('No H2H data')
    });
  }

  private updateSeoTags(match: Match) {
    if (!match) return;
    const isLive = ['1H', '2H', 'HT', 'ET', 'BT', 'P', 'Live', 'LIVE'].includes(match.status);
    const scoreText = match.homeScore !== null && match.awayScore !== null ? `(${match.homeScore}-${match.awayScore})` : '';
    const statusText = isLive
      ? (this.translationService.translate('match.live') || 'Live')
      : match.status === 'FT'
        ? (this.translationService.translate('match.finished') || 'Finished')
        : (this.translationService.translate('match.scheduled') || 'Scheduled');
    
    const title = `${match.homeTeamName} vs ${match.awayTeamName} ${scoreText} - ${statusText}`;
    const description = this.translationService.translateFormat('seo.match_detail.desc', {
      home: match.homeTeamName,
      away: match.awayTeamName,
      league: match.leagueName || this.translationService.translate('seo.league_fallback'),
    });
    
    this.seo.setMetaTags({
      title,
      description,
      urlPath: this.router.url
    });

    // Set SportsEvent structured data
    const eventSchema: Record<string, unknown> = {
      "@context": "https://schema.org",
      "@type": "SportsEvent",
      name: `${match.homeTeamName} vs ${match.awayTeamName}`,
      description,
      startDate: match.date,
      homeTeam: {
        "@type": "SportsTeam",
        name: match.homeTeamName
      },
      awayTeam: {
        "@type": "SportsTeam",
        name: match.awayTeamName
      },
      location: {
        "@type": "Place",
        name: match.venueName || match.leagueName || "Football Stadium"
      },
      league: match.leagueName,
      status: isLive ? "Live" : match.status === 'FT' ? "Finished" : "Scheduled"
    };

    this.seo.setStructuredData(eventSchema);
  }

  calculateH2HStats() {
    if (!this.h2h || !this.match) return;
    let homeWins = 0;
    let awayWins = 0;
    let draws = 0;
    const total = this.h2h.length;
    
    for (const f of this.h2h) {
      const isHomeTeamSame = f.homeTeamId === this.match.homeTeamId;
      const homeScore = f.homeScore ?? 0;
      const awayScore = f.awayScore ?? 0;

      // Ignore matches that haven't finished / haven't started if they don't have scores
      if (f.status === 'NS' || f.status === 'TBD' || (f.homeScore === null && f.awayScore === null)) {
          continue;
      }

      if (homeScore === awayScore) {
        draws++;
      } else if (homeScore > awayScore) {
        if (isHomeTeamSame) homeWins++; else awayWins++;
      } else {
        if (isHomeTeamSame) awayWins++; else homeWins++;
      }
    }

    const calculatedTotal = homeWins + awayWins + draws;
    if (calculatedTotal > 0) {
      this.h2hStats = {
        homeWins,
        draws,
        awayWins,
        homePercent: Math.round((homeWins / calculatedTotal) * 100),
        drawPercent: Math.round((draws / calculatedTotal) * 100),
        awayPercent: Math.round((awayWins / calculatedTotal) * 100),
        total: calculatedTotal
      };
    }
  }

  getEventIcon(type: string, detail: string) {
    if (type === 'Goal') return '⚽';
    if (type === 'Card' && detail === 'Yellow Card') return '🟨';
    if (type === 'Card' && detail === 'Red Card') return '🟥';
    if (type === 'subst') return '🔄';
    return '⏱️';
  }
  
  // Helper for Stats tab
  getStatValue(teamId: number, type: string): string {
    if (!this.details || !this.details.statistics) return '0';
    const stat = this.details.statistics.find(s => s.teamId === teamId && s.type === type);
    return stat ? stat.value : '0';
  }

  getStatTypeKey(type: string): string {
    const t = (type || '').trim().toLowerCase();
    const map: Record<string, string> = {
      'shots on goal': 'match.stats.shots_on_goal',
      'shots off goal': 'match.stats.shots_off_goal',
      'shorts off goal': 'match.stats.shots_off_goal',
      'total shots': 'match.stats.total_shots',
      'blocked shots': 'match.stats.blocked_shots',
      'shots insidebox': 'match.stats.shots_insidebox',
      'shots outsidebox': 'match.stats.shots_outsidebox',
      'fouls': 'match.stats.fouls',
      'corner kicks': 'match.stats.corner_kicks',
      'offsides': 'match.stats.offsides',
      'ball possession': 'match.stats.ball_possession',
      'yellow cards': 'match.stats.yellow_cards',
      'red cards': 'match.stats.red_cards',
      'goalkeeper saves': 'match.stats.goalkeeper_saves',
      'total passes': 'match.stats.total_passes',
      'passes accurate': 'match.stats.passes_accurate',
      'passes %': 'match.stats.passes_percent',
      'expected_goals': 'match.stats.xg'
    };
    return map[t] ?? type;
  }

  getStatPercentage(homeValue: string, awayValue: string, isHome: boolean): number {
    const parse = (val: string) => {
      if (!val) return 0;
      if (val.includes('%')) return parseInt(val.replace('%', ''), 10);
      return parseInt(val, 10) || 0;
    };
    
    const h = parse(homeValue);
    const a = parse(awayValue);
    const total = h + a;
    
    if (total === 0) return 50;
    return isHome ? (h / total) * 100 : (a / total) * 100;
  }

  getUniqueStatTypes(): string[] {
    if (!this.details || !this.details.statistics) return [];
    return [...new Set(this.details.statistics.map(s => s.type))];
  }

  getOddsNameKey(name: string): string {
    const n = (name || '').trim().toLowerCase();
    const map: Record<string, string> = {
      'match winner': 'match.odds.match_winner',
      'home/away': 'match.odds.home_away',
      'second half winner': 'match.odds.second_half_winner',
      'first half winner': 'match.odds.first_half_winner',
      'ht/ft double': 'match.odds.ht_ft_double',
      'asian handicap': 'match.odds.asian_handicap',
      'asian handicap first half': 'match.odds.asian_handicap_first_half',
      'asian handicap (2nd half)': 'match.odds.asian_handicap_second_half',
      'goals over/under': 'match.odds.goals_over_under',
      'goals over/under first half': 'match.odds.goals_over_under_first_half',
      'goals over/under - second half': 'match.odds.goals_over_under_second_half',
      'over/under': 'match.odds.over_under',
      'double chance': 'match.odds.double_chance',
      'double chance - first half': 'match.odds.double_chance_first_half',
      'double chance - second half': 'match.odds.double_chance_second_half',
      'both teams score': 'match.odds.both_teams_score',
      'both teams score - first half': 'match.odds.btts_first_half',
      'both teams to score - second half': 'match.odds.btts_second_half',
      'clean sheet - away': 'match.odds.clean_sheet_away',
      'win to nil - home': 'match.odds.win_to_nil_home',
      'win to nil - away': 'match.odds.win_to_nil_away',
      'win to nil': 'match.odds.win_to_nil',
      'highest scoring half': 'match.odds.highest_scoring_half',
      'team to score first': 'match.odds.team_to_score_first',
      'team to score last': 'match.odds.team_to_score_last',
      'win both halves': 'match.odds.win_both_halves',
      'home odd/even': 'match.odds.home_odd_even',
      'away odd/even': 'match.odds.away_odd_even',
      'to win either half': 'match.odds.to_win_either_half',
      'home team exact goals number': 'match.odds.home_team_exact_goals_number',
      'away team exact goals number': 'match.odds.away_team_exact_goals_number',
      'results/both teams score': 'match.odds.results_btts',
      'result/total goals': 'match.odds.result_total_goals',
      'exact score': 'match.odds.exact_score',
      'correct score - first half': 'match.odds.correct_score_first_half',
      'correct score - second half': 'match.odds.correct_score_second_half',
      'total - home': 'match.odds.total_home',
      'total - away': 'match.odds.total_away',
      'odd/even': 'match.odds.odd_even',
      'odd/even - first half': 'match.odds.odd_even_first_half',
      'odd/even - second half': 'match.odds.odd_even_second_half',
      'handicap result': 'match.odds.handicap_result',
      'handicap result - first half': 'match.odds.handicap_result_first_half',
      'draw no bet (1st half)': 'match.odds.draw_no_bet_first_half',
      'draw no bet (2nd half)': 'match.odds.draw_no_bet_second_half',
      'goal line': 'match.odds.goal_line',
      'goal line (1st half)': 'match.odds.goal_line_first_half',

      // Time-window 1X2
      '1x2 - 15 minutes': 'match.odds.1x2_15m',
      '1x2 - 30 minutes': 'match.odds.1x2_30m',
      '1x2 - 60 minutes': 'match.odds.1x2_60m',
      '1x2 - 75 minutes': 'match.odds.1x2_75m',

      // Corners
      'corners 1x2': 'match.odds.corners_1x2',
      'corners 1x2 (1st half)': 'match.odds.corners_1x2_first_half',
      'corners 1x2 (2nd half)': 'match.odds.corners_1x2_second_half',
      'corners. double chance': 'match.odds.corners_double_chance',
      'corners asian handicap': 'match.odds.corners_asian_handicap',
      'corners asian handicap (1st half)': 'match.odds.corners_asian_handicap_first_half',
      'corners asian handicap (2nd half)': 'match.odds.corners_asian_handicap_second_half',
      'corners. european handicap': 'match.odds.corners_european_handicap',
      'home corners over/under': 'match.odds.home_corners_over_under',
      'away corners over/under': 'match.odds.away_corners_over_under',
      'total corners (1st half)': 'match.odds.total_corners_first_half',
      'total corners (2nd half)': 'match.odds.total_corners_second_half',
      'home total corners (1st half)': 'match.odds.home_total_corners_first_half',
      'home total corners (2nd half)': 'match.odds.home_total_corners_second_half',
      'away total corners (1st half)': 'match.odds.away_total_corners_first_half',
      'away total corners (2nd half)': 'match.odds.away_total_corners_second_half',
      'total corners (3 way)': 'match.odds.total_corners_3way',

      // Fouls
      'fouls. 1x2': 'match.odds.fouls_1x2',
      'fouls. double chance': 'match.odds.fouls_double_chance',
      'fouls. handicap': 'match.odds.fouls_handicap',
      'fouls. odd/even': 'match.odds.fouls_odd_even',

      // Offsides
      'offsides 1x2': 'match.odds.offsides_1x2',
      'offsides double chance': 'match.odds.offsides_double_chance',
      'offsides handicap': 'match.odds.offsides_handicap',

      // Shots / shots on target
      'shotontarget 1x2': 'match.odds.shots_on_target_1x2',
      'shots.1x2': 'match.odds.shots_1x2',
      'shotontarget handicap': 'match.odds.shots_on_target_handicap',

      // Yellow cards
      'yellow cards 1x2': 'match.odds.yellow_cards_1x2',
      'yellow cards 1x2 (1st half)': 'match.odds.yellow_cards_1x2_first_half',
      'yellow cards 1x2 (2nd half)': 'match.odds.yellow_cards_1x2_second_half',
      'yellow double chance': 'match.odds.yellow_double_chance',
      'yellow asian handicap': 'match.odds.yellow_asian_handicap',
      'yellow asian handicap (1st half)': 'match.odds.yellow_asian_handicap_first_half',
      'yellow asian handicap (2nd half)': 'match.odds.yellow_asian_handicap_second_half',
      'yellow over/under': 'match.odds.yellow_over_under',
      'yellow over/under (1st half)': 'match.odds.yellow_over_under_first_half',
      'yellow over/under (2nd half)': 'match.odds.yellow_over_under_second_half',

      // Cards (general)
      'cards asian handicap': 'match.odds.cards_asian_handicap',
      'cards european handicap': 'match.odds.cards_european_handicap',
      'cards over/under': 'match.odds.cards_over_under',
      'cards over/under between 0 and 10 m': 'match.odds.cards_over_under_0_10m',
      'home team total cards': 'match.odds.home_team_total_cards',
      'away team total cards': 'match.odds.away_team_total_cards',

      // Corners/European handicap and match european handicap variants
      'european handicap (2nd half)': 'match.odds.european_handicap_second_half',

      // Time windows over/under
      'over/under 15m-30m': 'match.odds.over_under_15_30',
      'over/under 30m-45m': 'match.odds.over_under_30_45',

      // Team totals / team to score (by half)
      'home team total goals(1st half)': 'match.odds.home_team_total_goals_first_half',
      'home team total goals(2nd half)': 'match.odds.home_team_total_goals_second_half',
      'away team total goals(1st half)': 'match.odds.away_team_total_goals_first_half',
      'away team total goals(2nd half)': 'match.odds.away_team_total_goals_second_half',
      'home team score a goal (1st half)': 'match.odds.home_team_score_goal_first_half',
      'home team score a goal (2nd half)': 'match.odds.home_team_score_goal_second_half',
      'away team score a goal (1st half)': 'match.odds.away_team_score_goal_first_half',
      'away team score a goal (2nd half)': 'match.odds.away_team_score_goal_second_half',

      // Combined bets / margins
      'total goals/both teams to score': 'match.odds.total_goals_btts',
      'winning margin': 'match.odds.winning_margin',

      // Highest scoring half (team specific)
      'home highest scoring half': 'match.odds.home_highest_scoring_half',
      'away highest scoring half': 'match.odds.away_highest_scoring_half',

      // Win both halves (team specific)
      'home win both halves': 'match.odds.home_win_both_halves',
      'away win both halves': 'match.odds.away_win_both_halves',

      // Exact goals number by half
      'exact goals number': 'match.odds.exact_goals_number',
      'exact goals number - first half': 'match.odds.exact_goals_number_first_half',
      'second half exact goals number': 'match.odds.exact_goals_number_second_half',

      // Team to score (3-way) by half
      'first team to score (3 way) 1st half': 'match.odds.first_team_to_score_3way_first_half',

      // Cards / red card by half
      'red card in the match (1st half)': 'match.odds.red_card_match_first_half',

      // Player / scoring related
      'anytime goal scorer': 'match.odds.anytime_goal_scorer',
      'home anytime goal scorer': 'match.odds.home_anytime_goal_scorer',
      'away anytime goal scorer': 'match.odds.away_anytime_goal_scorer',
      'first goal scorer': 'match.odds.first_goal_scorer',
      'last goal scorer': 'match.odds.last_goal_scorer',
      'home first goal scorer': 'match.odds.home_first_goal_scorer',
      'away first goal scorer': 'match.odds.away_first_goal_scorer',
      'home last goal scorer': 'match.odds.home_last_goal_scorer',
      'away last goal scorer': 'match.odds.away_last_goal_scorer',
      'own goal': 'match.odds.own_goal',
      'player assists': 'match.odds.player_assists',
      'away player assists': 'match.odds.away_player_assists',
      'home player assists': 'match.odds.home_player_assists',
      'away player shots on target total': 'match.odds.away_player_shots_on_target_total',
      'away player shots': 'match.odds.away_player_shots',
      'away player shots total': 'match.odds.away_player_shots_total',
      'home player shots on target total': 'match.odds.home_player_shots_on_target_total',
      'home player shots': 'match.odds.home_player_shots',
      'home player shots total': 'match.odds.home_player_shots_total',
      'player shots on target': 'match.odds.player_shots_on_target',
      'player fouls committed': 'match.odds.player_fouls_committed',
      'player points': 'match.odds.player_points',
      'player to be booked': 'match.odds.player_to_be_booked',
      'player singles': 'match.odds.player_singles',
      'player triples': 'match.odds.player_triples',
      'goalkeeper saves': 'match.odds.goalkeeper_saves',
      'total tackles': 'match.odds.total_tackles',
      'rcard': 'match.odds.rcard',

      // Goal method
      'first goal method': 'match.odds.first_goal_method',
      'away goal method header': 'match.odds.away_goal_method_header',
      'home goal method header': 'match.odds.home_goal_method_header',
      'goal method outside the box': 'match.odds.goal_method_outside_the_box',

      // Goal by time windows
      'goal in 1-15 minutes': 'match.odds.goal_in_1_15_minutes',
      'goal in 16-30 minutes': 'match.odds.goal_in_16_30_minutes',
      'goal in 31-45 minutes': 'match.odds.goal_in_31_45_minutes',
      'goal in 46-60 minutes': 'match.odds.goal_in_46_60_minutes',
      'goal in 61-75 minutes': 'match.odds.goal_in_61_75_minutes',
      'goal in 76-90 minutes': 'match.odds.goal_in_76_90_minutes',

      // Comeback & win (team specific)
      'away come from behind and win': 'match.odds.away_come_from_behind_and_win',
      'home come from behind and win': 'match.odds.home_come_from_behind_and_win',

      // Team to score / by halves
      'home team score a goal': 'match.odds.home_team_score_goal',
      'away team score a goal': 'match.odds.away_team_score_goal',
      'to score in both halves': 'match.odds.to_score_both_halves',
      'to score in both halves by teams': 'match.odds.to_score_both_halves_by_teams',
      'home team will score in both halves': 'match.odds.home_team_score_both_halves',
      'away team will score in both halves': 'match.odds.away_team_score_both_halves',

      // Misc winners / draws / penalties
      'first 10 min winner': 'match.odds.first_10_min_winner',
      'scoring draw': 'match.odds.scoring_draw',
      'to score a penalty': 'match.odds.to_score_a_penalty',
      'to miss a penalty': 'match.odds.to_miss_a_penalty',
      'to win from behind': 'match.odds.to_win_from_behind',

      // Totals: fouls / offsides / shots
      'fouls. home total': 'match.odds.fouls_home_total',
      'fouls. away total': 'match.odds.fouls_away_total',
      'fouls. total': 'match.odds.fouls_total',
      'offsides home total': 'match.odds.offsides_home_total',
      'offsides away total': 'match.odds.offsides_away_total',
      'offsides total': 'match.odds.offsides_total',
      'total shotongoal': 'match.odds.total_shots_on_goal',
      'total shots': 'match.odds.total_shots',

      // Additional markets (scorers / team to score / penalties / misc)
      'both teams to score in both halves': 'match.odds.btts_both_halves',
      'score draw': 'match.odds.score_draw',
      '{n} by {n}': 'match.odds.n_by_n',
      'more': 'match.odds.more',

      // Corners / yellow additional labels
      'away team yellow cards': 'match.odds.away_team_yellow_cards',
      'home team yellow cards': 'match.odds.home_team_yellow_cards',
      'yellow odd/even': 'match.odds.yellow_odd_even',
      'corners over under': 'match.odds.corners_over_under',
      'corners over/under': 'match.odds.corners_over_under',
      'corners race to': 'match.odds.corners_race_to',
      'corners. odd/even': 'match.odds.corners_odd_even',
      'corners. total (range)': 'match.odds.corners_total_range',
      'corners. total between 0 and 10m': 'match.odds.corners_total_0_10m',
      'multicorners': 'match.odds.multicorners',
      'total shot on goal': 'match.odds.total_shots_on_goal',

      // Unknown code from some feeds
      'rtg_h1': 'match.odds.rtg_h1'
    };
    return map[n] ?? name;
  }

  getOddsValueKey(val: string): string {
    const original = (val || '').trim();
    const v = original.toLowerCase();
    const map: Record<string, string> = {
      'home': 'match.odds.home',
      'away': 'match.odds.away',
      'draw': 'match.odds.draw',
      'yes': 'match.odds.yes',
      'no': 'match.odds.no',
      'no goalscorer': 'match.odds.no_goalscorer',
      'odd': 'match.odds.odd',
      'even': 'match.odds.even',
      '1st half': 'match.odds.first_half',
      '2nd half': 'match.odds.second_half',
      'equal': 'match.odds.equal',
      'home/draw': 'match.odds.home_draw',
      'home/away': 'match.odds.home_away',
      'draw/away': 'match.odds.draw_away'
    };
    
    if (map[v]) return map[v];
    
    if (v.startsWith('over ')) return 'match.odds.over|' + val.substring(5);
    if (v.startsWith('under ')) return 'match.odds.under|' + val.substring(6);

    // Translate handicap-like values: "Home +0.25", "Away -1", "Draw +2"
    if (v.startsWith('home ')) return 'match.odds.home|' + original.substring(5);
    if (v.startsWith('away ')) return 'match.odds.away|' + original.substring(5);
    if (v.startsWith('draw ')) return 'match.odds.draw|' + original.substring(5);
    
    return val;
  }
  
  formatOddsValue(val: string, translationService: any): string {
    // Translate composite values like "Home/Home", "Home/Draw", "Away/Over 2.5"
    if (val && val.includes('/')) {
      const parts = val.split('/').map(p => p.trim()).filter(Boolean);
      if (parts.length >= 2) {
        const translatedParts = parts.map(p => this.formatOddsValue(p, translationService));
        return translatedParts.join('/');
      }
    }

    const keyStr = this.getOddsValueKey(val);
    if (keyStr.includes('|')) {
      const parts = keyStr.split('|');
      const translated = translationService.translate(parts[0]);
      return translated !== parts[0] ? `${translated} ${parts[1]}` : val;
    }
    const translated = translationService.translate(keyStr);
    return translated !== keyStr ? translated : val;
  }
}
