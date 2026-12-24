using System;

namespace MainApp.Workers.Options
{
    public sealed class WorldCupDigestWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan IdleInterval { get; set; } = TimeSpan.FromMinutes(15);
        public TimeSpan LiveInterval { get; set; } = TimeSpan.FromSeconds(30);
        public int PerFixtureDelayMs { get; set; } = 250;
        public TimeSpan StandingsInterval { get; set; } = TimeSpan.FromMinutes(30);
        public TimeSpan TopScorersInterval { get; set; } = TimeSpan.FromHours(2);
        public TimeSpan InjuriesInterval { get; set; } = TimeSpan.FromHours(6);
        public TimeSpan RetentionCleanupInterval { get; set; } = TimeSpan.FromHours(24);
        public int InjuriesLookbackDays { get; set; } = 3;
    }
}
