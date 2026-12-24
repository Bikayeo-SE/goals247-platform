using System;

namespace MainApp.Workers.Options
{
    public class HistoricalBackfillWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public bool RunOnStartup { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);
        public int StepDelayMs { get; set; } = 500;
        public TimeSpan MatchDetailsSeasonRetryBudget { get; set; } = TimeSpan.FromMinutes(30);
    }
}
