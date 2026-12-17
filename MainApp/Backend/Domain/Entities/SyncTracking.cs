using System;

namespace MainApp.Domain.Entities
{
    public class SyncTracking
    {
        public string Id { get; set; } = string.Empty; // Format: {DataType}_{LeagueId}_{Season}

        public string DataType { get; set; } = string.Empty; // e.g., "Teams", "FixturesAndStandings"
        public int LeagueId { get; set; }
        public int Season { get; set; }

        /// <summary>"started" | "done" | "failed"</summary>
        public string Status { get; set; } = "started";

        public DateTime? StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime LastSyncAt { get; set; }
        public int RetryCount { get; set; }
        public string? Error { get; set; }

        // Keep for backward compat; maps to Status == "done"
        public bool IsCompleted
        {
            get => Status == "done";
            set { if (value) { Status = "done"; CompletedAt ??= DateTime.UtcNow; } }
        }
    }
}
