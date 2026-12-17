export interface MatchOdds {
  id?: string;
  eventId: string;
  timestamp: string;
  bookmaker: string;
  handicap: number;
  homeOdds: number;
  awayOdds: number;
  overUnder: number;
}