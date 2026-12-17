export interface Player {
  playerId: string;
  name: string;
  teamId: string;
  position: string;
  nationality: string;
  age: number;
  height: number;
  weight: number;
  photoUrl: string;
  statistics?: PlayerStatistic[];
}

export interface PlayerStatistic {
  teamId: number;
  teamName: string;
  teamLogo: string;
  leagueId?: number;
  leagueName: string;
  season: string;
  
  appearences: number;
  lineups: number;
  minutes: number;
  number?: number;
  position: string;
  rating: string;
  captain: boolean;

  goals: number;
  conceded: number;
  assists: number;
  saves: number;

  passesTotal: number;
  passesKey: number;
  passesAccuracy: number;

  tacklesTotal: number;
  blocks: number;
  interceptions: number;

  duelsTotal: number;
  duelsWon: number;

  dribblesAttempts: number;
  dribblesSuccess: number;
  dribblesPast: number;

  foulsDrawn: number;
  foulsCommitted: number;

  yellowCards: number;
  yellowRedCards: number;
  redCards: number;

  penaltiesWon: number;
  penaltiesCommited: number;
  penaltiesScored: number;
  penaltiesMissed: number;
  penaltiesSaved: number;
}
