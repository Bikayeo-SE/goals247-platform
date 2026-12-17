using System;

namespace MainApp.Domain.Entities
{
    /// <summary>
    /// Records every exception raised while a worker is crawling.
    /// Helps debugging and protects data integrity.
    /// </summary>
    public class WorkerErrorLog
    {
        /// <summary>GUID</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>Worker name: "DailyDynamicWorker", "MasterDataWorker", ...</summary>
        public string WorkerName { get; set; } = string.Empty;

        /// <summary>Context: "FixturesAndStandings", "Entities/Players", ...</summary>
        public string Context { get; set; } = string.Empty;

        /// <summary>LeagueId (0 when not applicable)</summary>
        public int LeagueId { get; set; }

        /// <summary>Season (0 when not applicable)</summary>
        public int Season { get; set; }

        /// <summary>"RateLimit" | "ApiFailure" | "Unknown" | "JsonError" | "NetworkError"</summary>
        public string ErrorType { get; set; } = "Unknown";

        /// <summary>Exception message</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>Full stack trace</summary>
        public string? StackTrace { get; set; }

        /// <summary>Inner exception message</summary>
        public string? InnerMessage { get; set; }

        public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    }
}
