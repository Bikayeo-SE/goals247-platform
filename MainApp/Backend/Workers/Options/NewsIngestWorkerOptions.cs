using System;
using System.Collections.Generic;

namespace MainApp.Workers.Options
{
    public sealed class NewsIngestWorkerOptions
    {
        public bool Enabled { get; set; } = true;
        public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(10);
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(15);
        public int MaxRetries { get; set; } = 2;
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);
        public int MaxItemsPerFeed { get; set; } = 50;
        /// <summary>
        /// Languages to ingest. ISO-639-1, lowercase.
        /// </summary>
        public List<string> Languages { get; set; } = new() { "en", "vi", "zh", "th" };
        public List<RssAllowlistSource> Allowlist { get; set; } = new();
    }

    public sealed class RssAllowlistSource
    {
        public bool Enabled { get; set; } = true;
        public string SourceName { get; set; } = string.Empty;
        /// <summary>
        /// Fixed RSS feed URL (legacy).
        /// </summary>
        public string FeedUrl { get; set; } = string.Empty;
        /// <summary>
        /// RSS feed URL template with a {lang} placeholder. Takes priority when set.
        /// Example: https://example.com/rss?lang={lang}&limit=50
        /// </summary>
        public string? FeedUrlTemplate { get; set; }
        /// <summary>
        /// Pins the source to one language (optional). If null/empty, the worker loops over Options.Languages.
        /// </summary>
        public string? Language { get; set; }
        public string? SourceUrl { get; set; } = string.Empty;
        /// <summary>
        /// Legacy: only for the old CN sources. Ignored when running with Languages + FeedUrlTemplate.
        /// </summary>
        public bool RequireChinese { get; set; } = false;
        public string IncludeRegex { get; set; } = string.Empty;
        public string ExcludeRegex { get; set; } = string.Empty;
    }
}
