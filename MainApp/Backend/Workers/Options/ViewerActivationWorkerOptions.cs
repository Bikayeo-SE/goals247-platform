using System;

namespace MainApp.Workers.Options
{
    public sealed class ViewerActivationWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);
        public int BatchSize { get; set; } = 500;
    }
}

