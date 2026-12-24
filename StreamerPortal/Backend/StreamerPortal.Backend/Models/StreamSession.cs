using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace StreamerPortal.Backend.Models
{
    public class StreamSession
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string StreamerId { get; set; } = null!;

        public string PushUrl { get; set; } = null!;

        public string PlayUrl { get; set; } = null!;

        public string Status { get; set; } = "Live"; // Live, Ended
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
