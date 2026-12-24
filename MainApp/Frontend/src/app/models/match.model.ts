export interface Match {
  id: number;
  leagueId: number;
  leagueName: string;
  leagueLogo: string;
  season: number;
  round?: string;
  group?: string | null;
  date: string;
  status: string;
  elapsed: number;
  homeTeamId: number;
  homeTeamName: string;
  homeTeamLogo: string;
  awayTeamId: number;
  awayTeamName: string;
  awayTeamLogo: string;
  homeScore: number | null;
  awayScore: number | null;
  venueId: number | null;
  venueName?: string;
  venueCity?: string;
  referee: string;
}
