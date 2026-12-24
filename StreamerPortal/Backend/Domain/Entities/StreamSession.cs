using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Domain.Entities
{
    public class StreamSession
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string StreamerId { get; set; } = null!;

        public string StreamerNickname { get; set; } = null!;

        public string StreamerNicknameNormalized { get; set; } = null!;

        public string Title { get; set; } = null!;

        public string TitleNormalized { get; set; } = null!;

        public string StreamName { get; set; } = null!;

        public string PushUrl { get; set; } = null!;

        public string PlayUrl { get; set; } = null!;

        public string Status { get; set; } = "new"; // new, live, end

        public DateTime? StartDatetime { get; set; }

        public DateTime? EndDatetime { get; set; }
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int? FixtureId { get; set; }

        public byte[]? ThumbnailData { get; set; }

        public string? ThumbnailContentType { get; set; }

        public DateTime? ThumbnailUpdatedAt { get; set; }
    }
}
