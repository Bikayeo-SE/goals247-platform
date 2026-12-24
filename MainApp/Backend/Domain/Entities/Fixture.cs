using System;

namespace MainApp.Domain.Entities
{
    public class Fixture
    {
        public int Id { get; set; } // API-Football ID
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public string Round { get; set; } = string.Empty;
        public string? Group { get; set; }
        public DateTime Date { get; set; }
        public string Status { get; set; } = string.Empty; // e.g. "NS", "LIVE", "FT", "HT"
        public int Elapsed { get; set; } // Minute of the match
        
        public int HomeTeamId { get; set; }
        public int AwayTeamId { get; set; }
        public int? HomeScore { get; set; }
        public int? AwayScore { get; set; }
        
        public int? VenueId { get; set; }
        // Option A: store venue info directly on Fixture so API can return it without extra joins.
        public string VenueName { get; set; } = string.Empty;
        public string VenueCity { get; set; } = string.Empty;
        public string Referee { get; set; } = string.Empty;
    }
}
