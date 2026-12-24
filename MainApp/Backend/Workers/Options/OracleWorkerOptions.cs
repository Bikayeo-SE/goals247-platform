using System;

namespace MainApp.Workers.Options
{
    public sealed class OracleWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);
        public int WindowHours { get; set; } = 24;
        public int MaxFixturesPerRun { get; set; } = 60;
        public int PerFixtureDelayMs { get; set; } = 250;
        public int CacheTtlMinutes { get; set; } = 10;
        public int HotWindowMinutes { get; set; } = 120;
        public int OddsRefreshMinutes { get; set; } = 15;
        public int OddsRefreshMinutesHot { get; set; } = 5;
        public int PredictionFullRefreshMinutes { get; set; } = 30;
        public int PredictionFullRefreshMinutesHot { get; set; } = 10;
        public int DetailCacheTtlMinutes { get; set; } = 30;
        public int TopScorelines { get; set; } = 3;
    }
}
