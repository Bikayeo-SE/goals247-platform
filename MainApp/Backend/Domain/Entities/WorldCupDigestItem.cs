using System;

namespace MainApp.Domain.Entities
{
    public sealed class WorldCupDigestItem
    {
        public string Id { get; set; } = string.Empty;
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public DateTime EventTime { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public int? FixtureId { get; set; }
        public int? TeamId { get; set; }
        public int? PlayerId { get; set; }
    }
}

