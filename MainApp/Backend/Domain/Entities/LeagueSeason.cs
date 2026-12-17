using System;

namespace MainApp.Domain.Entities
{
    /// <summary>
    /// Crawl state of one league-season.
    /// The worker picks entries with status "not_yet" ordered by tier ASC, leagueId ASC, season ASC.
    /// </summary>
    public class LeagueSeason
    {
        /// <summary>Format: {LeagueId}_{Season}</summary>
        public string Id { get; set; } = string.Empty;

        public int LeagueId { get; set; }
        public int Season { get; set; }

        /// <summary>Crawl priority: 1 = highest, 3 = lowest.</summary>
        public int Tier { get; set; } = 3;

        /// <summary>"not_yet" | "in_progress" | "done" | "failed"</summary>
        public string Status { get; set; } = "not_yet";

        public DateTime? StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime? LastErrorAt { get; set; }
        public int RetryCount { get; set; }
        public string? Error { get; set; }
    }
}
