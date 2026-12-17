using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class Standing
    {
        public string Id { get; set; } = string.Empty; // e.g. "leagueId_season"
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public List<StandingRank> Rankings { get; set; } = new();
    }

    public class StandingRank
    {
        public int Rank { get; set; }
        public int TeamId { get; set; }
        public string TeamName { get; set; } = string.Empty;
        public int Points { get; set; }
        public int GoalsDiff { get; set; }
        public string Group { get; set; } = string.Empty;
        public string Form { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        
        public StandingRecord All { get; set; } = new();
        public StandingRecord Home { get; set; } = new();
        public StandingRecord Away { get; set; } = new();
        public string Update { get; set; } = string.Empty;
    }

    public class StandingRecord
    {
        public int Played { get; set; }
        public int Win { get; set; }
        public int Draw { get; set; }
        public int Lose { get; set; }
        public StandingGoals Goals { get; set; } = new();
    }

    public class StandingGoals
    {
        public int For { get; set; }
        public int Against { get; set; }
    }
}
