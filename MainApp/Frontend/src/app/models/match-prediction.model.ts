export interface MatchPrediction {
  id?: string;
  eventId: string;
  winner: string;
  winOrDraw: boolean;
  advice: string;
  percentHome: string;
  percentDraw: string;
  percentAway: string;
  updatedAt: string;
}

