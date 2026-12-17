using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Domain.Entities
{
    public class StreamerHourlyRate
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string StreamerId { get; set; } = null!;

        public string Currency { get; set; } = "CNY";

        public decimal RatePerHour { get; set; }

        public DateTime EffectiveFromUtc { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}

