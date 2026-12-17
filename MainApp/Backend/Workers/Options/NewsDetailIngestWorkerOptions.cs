using System;

namespace MainApp.Workers.Options
{
    public sealed class NewsDetailIngestWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(2);
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
        public int MaxRetries { get; set; } = 2;
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);
        public int MaxItemsPerRun { get; set; } = 10;
        public int MaxAttemptCount { get; set; } = 5;
        public int MaxImagesPerArticle { get; set; } = 0;
        public int MaxContentLength { get; set; } = 20000;
        public int MinContentLength { get; set; } = 80;
        public int PerItemDelayMs { get; set; } = 200;
    }
}
