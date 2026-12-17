using System;
using System.Collections.Generic;

namespace MainApp.Workers.Options
{
    public sealed class RealtimeWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);
        public int CacheTtlMinutes { get; set; } = 5;
        public int FinishedMatchDelayMs { get; set; } = 1000;

        /// <summary>
        /// LeagueIds allowed to fetch live fixtures.
        /// </summary>
        public List<int> LeagueAllowlist { get; set; } = new();

        /// <summary>
        /// Caps the "missing-from-api" matches handled per loop when the live API returns an empty/partial list, to avoid an API call storm.
        /// </summary>
        public int MaxFinalizePerRun { get; set; } = 10;
    }
}

