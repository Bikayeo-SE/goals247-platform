export interface CoachCareerEntry {
  teamId: number;
  teamName: string;
  teamLogo: string;
  startDate: string | null;
  endDate: string | null;
}

export interface Coach {
  id: number;
  name: string;
  firstName: string;
  lastName: string;
  age: number;
  nationality: string;
  height: string;
  weight: string;
  photo: string;
  birthDate: string | null;
  birthPlace: string;
  birthCountry: string;
  teamId: number;
  career: CoachCareerEntry[];
}
