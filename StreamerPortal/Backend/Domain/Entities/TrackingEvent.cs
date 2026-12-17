using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Domain.Entities
{
    public class TrackingEvent
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string VisitorId { get; set; } = null!;

        public string SessionId { get; set; } = null!;

        public string EventType { get; set; } = null!;

        public string SourceApp { get; set; } = "mainapp";

        public string? Path { get; set; }

        public string? Referrer { get; set; }

        public string? UserAgent { get; set; }

        public string? CountryCode { get; set; }

        public string? CountryName { get; set; }

        public string? GeoSource { get; set; }

        public bool IsAuthenticated { get; set; }

        public string? UserRole { get; set; }

        public string? Username { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
