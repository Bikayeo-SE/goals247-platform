using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class Player
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Age { get; set; }
        public string Nationality { get; set; } = string.Empty;
        public string Height { get; set; } = string.Empty;
        public string Weight { get; set; } = string.Empty;
        public string Photo { get; set; } = string.Empty;
        public int? TeamId { get; set; } // Relationship with Team
        
        public List<PlayerStatistic> Statistics { get; set; } = new();
    }

    public class PlayerStatistic
    {
        public int TeamId { get; set; }
        public string TeamName { get; set; } = string.Empty;
        public string TeamLogo { get; set; } = string.Empty;
        public int? LeagueId { get; set; }
        public string LeagueName { get; set; } = string.Empty;
        public string Season { get; set; } = string.Empty;
        
        // Games
        public int Appearences { get; set; }
        public int Lineups { get; set; }
        public int Minutes { get; set; }
        public int? Number { get; set; }
        public string Position { get; set; } = string.Empty;
        public string Rating { get; set; } = string.Empty;
        public bool Captain { get; set; }

        // Goals
        public int Goals { get; set; }
        public int Conceded { get; set; }
        public int Assists { get; set; }
        public int Saves { get; set; }

        // Passes
        public int PassesTotal { get; set; }
        public int PassesKey { get; set; }
        public int PassesAccuracy { get; set; }

        // Tackles
        public int TacklesTotal { get; set; }
        public int Blocks { get; set; }
        public int Interceptions { get; set; }

        // Duels
        public int DuelsTotal { get; set; }
        public int DuelsWon { get; set; }

        // Dribbles
        public int DribblesAttempts { get; set; }
        public int DribblesSuccess { get; set; }
        public int DribblesPast { get; set; }

        // Fouls
        public int FoulsDrawn { get; set; }
        public int FoulsCommitted { get; set; }

        // Cards
        public int YellowCards { get; set; }
        public int YellowRedCards { get; set; }
        public int RedCards { get; set; }

        // Penalty
        public int PenaltiesWon { get; set; }
        public int PenaltiesCommited { get; set; }
        public int PenaltiesScored { get; set; }
        public int PenaltiesMissed { get; set; }
        public int PenaltiesSaved { get; set; }
    }
}
