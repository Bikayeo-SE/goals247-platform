using MainApp.Application.Interfaces;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System;
using System.Threading.Tasks;

namespace MainApp.Infrastructure.Data.Repositories
{
    public sealed class StreamerPortalUserRepository : IStreamerPortalUserRepository
    {
        private readonly IMongoCollection<UserDoc> _users;

        public StreamerPortalUserRepository(IMongoClient client)
        {
            var db = client.GetDatabase("streamerPortal");
            _users = db.GetCollection<UserDoc>("Users");
        }

        public async Task<StreamerPortalUserAvatar?> GetAvatarAsync(string streamerId)
        {
            if (!ObjectId.TryParse(streamerId, out var objId))
            {
                return null;
            }

            var doc = await _users.Find(u => u.Id == objId)
                .Project(u => new { u.AvatarData, u.AvatarContentType, u.AvatarUpdatedAt })
                .FirstOrDefaultAsync();

            if (doc == null || doc.AvatarData == null || doc.AvatarData.Length == 0 || string.IsNullOrWhiteSpace(doc.AvatarContentType) || !doc.AvatarUpdatedAt.HasValue)
            {
                return null;
            }

            return new StreamerPortalUserAvatar
            {
                Data = doc.AvatarData,
                ContentType = doc.AvatarContentType,
                UpdatedAtUtc = DateTime.SpecifyKind(doc.AvatarUpdatedAt.Value, DateTimeKind.Utc)
            };
        }

        [BsonIgnoreExtraElements]
        private sealed class UserDoc
        {
            [BsonId]
            public ObjectId Id { get; set; }

            public byte[]? AvatarData { get; set; }

            public string? AvatarContentType { get; set; }

            public DateTime? AvatarUpdatedAt { get; set; }
        }
    }
}

