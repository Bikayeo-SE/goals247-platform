using System;
using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public sealed class NewsArticle
    {
        public string Id { get; set; } = string.Empty;
        /// <summary>
        /// ISO-639-1 language code (lowercase). Examples: en, vi, zh, th.
        /// </summary>
        public string Language { get; set; } = "zh";
        public string SourceName { get; set; } = string.Empty;
        public string SourceUrl { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        /// <summary>
        /// Normalised URL for dedup (utm/fbclid and fragment removed...). Prevents duplicates across RSS sources.
        /// </summary>
        public string UrlNormalized { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Excerpt { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public string Status { get; set; } = "new";
        public string ContentText { get; set; } = string.Empty;
        public List<string> ContentImages { get; set; } = new();
        public int DetailAttemptCount { get; set; } = 0;
        public DateTime? DetailFetchedAt { get; set; }
        public string DetailLastError { get; set; } = string.Empty;
        public DateTime? DetailFailedAt { get; set; }
        public DateTime PublishedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public List<string> Tags { get; set; } = new();

        /// <summary>
        /// Content as blocks, to preserve the order of paragraphs and images.
        /// If empty, the UI may fall back to ContentText/ContentImages.
        /// </summary>
        public List<NewsContentBlock> ContentBlocks { get; set; } = new();
    }
}
