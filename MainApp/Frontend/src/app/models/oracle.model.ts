export interface OraclePredictionPercent {
  home?: string | null;
  draw?: string | null;
  away?: string | null;
}

export interface OracleConsensus {
  home: number;
  draw: number;
  away: number;
  confidenceScore: number;
  confidenceLabel: string;
  sources: string[];
}

export interface OracleScoreline {
  home: number;
  away: number;
  probability: number;
  source: string;
}

export interface OracleScorePredictions {
  fullTime: OracleScoreline[];
  halfTime: OracleScoreline[];
  secondHalf: OracleScoreline[];
}

export interface OracleOddsExcerpt {
  bookmakersCount: number;
  update?: string | null;
  marketsUsed: string[];
  marketsAvailable: string[];
}

export interface OraclePredictionItem {
  fixtureId: number;
  kickoffUtc: string;
  leagueId: number;
  leagueName: string;
  leagueLogo: string;
  season: number;
  round: string;
  homeTeamId: number;
  homeTeamName: string;
  homeTeamLogo: string;
  awayTeamId: number;
  awayTeamName: string;
  awayTeamLogo: string;
  predictedWinner: string;
  winOrDraw?: boolean | null;
  predictedFullTimeHome?: number | null;
  predictedFullTimeAway?: number | null;
  advice?: string | null;
  percent?: OraclePredictionPercent | null;
  consensus?: OracleConsensus | null;
  predictedFtScore?: OracleScoreline | null;
}

export interface OracleNext24h {
  generatedAtUtc: string;
  windowStartUtc: string;
  windowEndUtc: string;
  refreshedAtUtc?: string | null;
  items: OraclePredictionItem[];
}

export interface OracleFixtureDetail {
  generatedAtUtc: string;
  refreshedAtUtc?: string | null;
  overview: OraclePredictionItem;
  consensus: OracleConsensus;
  scores: OracleScorePredictions;
  predictionFull?: any;
  odds?: OracleOddsExcerpt | null;
}
