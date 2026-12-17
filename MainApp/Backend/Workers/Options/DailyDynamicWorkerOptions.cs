using System;

namespace MainApp.Workers.Options
{
    public sealed class DailyDynamicWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public bool RunOnStartup { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);
        public int DaysAhead { get; set; } = 14;
        public int PerFixtureDelayMs { get; set; } = 500;
    }
}
