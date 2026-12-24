using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class TopScorer
    {
        public string Id { get; set; } = string.Empty; // Format: "leagueId_season"
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public List<PlayerScorer> Scorers { get; set; } = new();
    }

    public class PlayerScorer
    {
        public int PlayerId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public int TeamId { get; set; }
        public string TeamName { get; set; } = string.Empty;
        public int Goals { get; set; }
        public int Assists { get; set; }
        public int PenaltyGoals { get; set; }
    }
}
