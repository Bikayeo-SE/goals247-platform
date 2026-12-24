using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class MatchDetails
    {
        public int FixtureId { get; set; } // PK
        public MatchScore Score { get; set; } = new();
        public List<MatchEvent> Events { get; set; } = new();
        public MatchLineups Lineups { get; set; } = new();
        public List<MatchStatistic> Statistics { get; set; } = new();
    }

    public class MatchScore
    {
        public TeamScore Halftime { get; set; } = new();
        public TeamScore Fulltime { get; set; } = new();
        public TeamScore ExtraTime { get; set; } = new();
        public TeamScore Penalty { get; set; } = new();
    }

    public class TeamScore
    {
        public int? Home { get; set; }
        public int? Away { get; set; }
    }

    public class MatchEvent
    {
        public int Time { get; set; }
        public int? ExtraTime { get; set; }
        public int TeamId { get; set; }
        public int PlayerId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public int? AssistId { get; set; }
        public string AssistName { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // Goal, Card, Subst
        public string Detail { get; set; } = string.Empty; // Yellow Card, Normal Goal
        public string Comments { get; set; } = string.Empty;
    }

    public class MatchLineups
    {
        public TeamLineup Home { get; set; } = new();
        public TeamLineup Away { get; set; } = new();
    }

    public class TeamLineup
    {
        public int TeamId { get; set; }
        public string Formation { get; set; } = string.Empty;
        public List<LineupPlayer> StartingXI { get; set; } = new();
        public List<LineupPlayer> Substitutes { get; set; } = new();
        public int CoachId { get; set; }
        public string CoachName { get; set; } = string.Empty;
    }

    public class LineupPlayer
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Number { get; set; }
        public string Position { get; set; } = string.Empty;
    }

    public class MatchStatistic
    {
        public int TeamId { get; set; }
        public string Type { get; set; } = string.Empty; // e.g. "Ball Possession"
        public string Value { get; set; } = string.Empty; // e.g. "55%" or "12"
    }
}
