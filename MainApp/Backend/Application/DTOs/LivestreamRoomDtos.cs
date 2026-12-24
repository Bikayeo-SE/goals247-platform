using System;

namespace MainApp.Application.DTOs
{
    /// <summary>
    /// DTO for livestream room list and detail responses
    /// </summary>
    public class LivestreamRoomDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public string? AvatarUrl { get; set; }
        public string? ThumbnailUrl { get; set; }
        public DateTime? StartDatetime { get; set; }
        public string PushUrl { get; set; } = string.Empty;
        public string PlayUrl { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public int Viewers { get; set; }
        
        // Match information
        public int? FixtureId { get; set; }
        public string? HomeTeam { get; set; }
        public string? AwayTeam { get; set; }
        public string? HomeTeamLogo { get; set; }
        public string? AwayTeamLogo { get; set; }
        public string? MatchStatus { get; set; }
        public string? MatchScore { get; set; }
        public string? MatchTime { get; set; }
        public string? VenueName { get; set; }
    }

    /// <summary>
    /// Request model for creating a room
    /// </summary>
    public class CreateRoomRequest
    {
        public string StreamerId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
    }
}
