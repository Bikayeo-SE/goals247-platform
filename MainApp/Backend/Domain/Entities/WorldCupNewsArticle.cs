using System;
using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public sealed class WorldCupNewsArticle
    {
        public string Id { get; set; } = string.Empty;
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public string SourceName { get; set; } = string.Empty;
        public string SourceUrl { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Excerpt { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public DateTime PublishedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public List<string> Tags { get; set; } = new();
    }
}

