using System;

namespace MainApp.Application.DTOs
{
    public class FixtureDto
    {
        public int Id { get; set; }
        public int LeagueId { get; set; }
        public string LeagueName { get; set; } = string.Empty;
        public string LeagueLogo { get; set; } = string.Empty;
        
        public int Season { get; set; }
        public string Round { get; set; } = string.Empty;
        public string? Group { get; set; }
        public DateTime Date { get; set; }
        public string Status { get; set; } = string.Empty; 
        public int Elapsed { get; set; } 
        
        public int HomeTeamId { get; set; }
        public string HomeTeamName { get; set; } = string.Empty;
        public string HomeTeamLogo { get; set; } = string.Empty;
        
        public int AwayTeamId { get; set; }
        public string AwayTeamName { get; set; } = string.Empty;
        public string AwayTeamLogo { get; set; } = string.Empty;
        
        public int? HomeScore { get; set; }
        public int? AwayScore { get; set; }
        
        public int? VenueId { get; set; }
        public string VenueName { get; set; } = string.Empty;
        public string VenueCity { get; set; } = string.Empty;
        public string Referee { get; set; } = string.Empty;
    }
}
