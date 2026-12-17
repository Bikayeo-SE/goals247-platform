export interface StandingRecord {
  played: number;
  win: number;
  draw: number;
  lose: number;
  goals: {
    for: number;
    against: number;
  };
}

export interface LeagueStanding {
  rank: number;
  teamId: string;
  teamName: string;
  points: number;
  goalsDiff: number;
  group: string;
  form: string;
  status: string;
  description: string;
  all: StandingRecord;
  home: StandingRecord;
  away: StandingRecord;
  update: string;
}

export interface TopScorer {
  playerId: string;
  playerName: string;
  playerPhoto: string;
  teamId: string;
  teamName: string;
  teamLogo: string;
  goals: number;
}

export interface LeagueSeason {
  year: number;
  startDate?: string;
  endDate?: string;
  current: boolean;
}

export interface League {
  id?: string;
  leagueId: string;
  name: string;
  country: string;
  tier: number;
  season: number;
  availableSeasons: LeagueSeason[];
  standings: LeagueStanding[];
  topScorers?: TopScorer[];
}
