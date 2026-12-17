using System;

namespace MainApp.Domain.Entities
{
    public class LiveRoom
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string StreamerId { get; set; } = string.Empty;
        public string StreamerNickname { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string PushUrl { get; set; } = string.Empty;
        public string PlayUrl { get; set; } = string.Empty;
        public string Status { get; set; } = "Active"; // Active, Ended
        public DateTime? StartDatetime { get; set; }
        public int? FixtureId { get; set; }
        public byte[]? ThumbnailData { get; set; }
        public string? ThumbnailContentType { get; set; }
        public DateTime? ThumbnailUpdatedAt { get; set; }
    }
}
