using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System;

namespace Domain.Entities
{
    public class User
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string Username { get; set; } = null!;

        public string PasswordHash { get; set; } = null!;

        public string Role { get; set; } = "Streamer"; // Admin or Streamer

        public string? Name { get; set; }

        public string? Nickname { get; set; }

        public string? NicknameNormalized { get; set; }

        public DateTime? Birthday { get; set; }

        public string? Email { get; set; }

        public byte[]? AvatarData { get; set; }

        public string? AvatarContentType { get; set; }

        public DateTime? AvatarUpdatedAt { get; set; }

        [BsonIgnore]
        public bool ProfileComplete =>
            !string.IsNullOrWhiteSpace(Name) &&
            !string.IsNullOrWhiteSpace(Nickname) &&
            Birthday.HasValue &&
            !string.IsNullOrWhiteSpace(Email);
    }
}
