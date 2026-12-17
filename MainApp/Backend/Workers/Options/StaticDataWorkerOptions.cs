using System;

namespace MainApp.Workers.Options
{
    public sealed class StaticDataWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public bool RunOnStartup { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromDays(7);
        public int StepDelayMs { get; set; } = 1000;
    }
}
