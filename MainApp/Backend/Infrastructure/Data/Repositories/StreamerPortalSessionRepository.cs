using MainApp.Application.Interfaces;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MainApp.Infrastructure.Data.Repositories
{
    public class StreamerPortalSessionRepository : IStreamerPortalSessionRepository
    {
        private readonly IMongoCollection<StreamSessionDoc> _sessions;

        public StreamerPortalSessionRepository(IMongoClient client)
        {
            var db = client.GetDatabase("streamerPortal");
            _sessions = db.GetCollection<StreamSessionDoc>("StreamSessions");
        }

        public async Task<IReadOnlyList<StreamerPortalSession>> GetActiveAsync(int limit)
        {
            var docs = await _sessions
                .Find(s => s.Status == "live")
                .SortByDescending(s => s.CreatedAt)
                .Limit(limit)
                .ToListAsync();

            var result = new List<StreamerPortalSession>(docs.Count);
            foreach (var d in docs)
            {
                result.Add(d.ToModel());
            }

            return result;
        }

        public async Task<StreamerPortalSession?> GetByIdAsync(string id)
        {
            if (!ObjectId.TryParse(id, out var objId))
            {
                return null;
            }

            var doc = await _sessions.Find(s => s.Id == objId).FirstOrDefaultAsync();
            return doc?.ToModel();
        }

        [BsonIgnoreExtraElements]
        private class StreamSessionDoc
        {
            [BsonId]
            public ObjectId Id { get; set; }

            public string StreamerId { get; set; } = string.Empty;
            public string StreamerNickname { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string PushUrl { get; set; } = string.Empty;
            public string PlayUrl { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public System.DateTime CreatedAt { get; set; }
            public System.DateTime? StartDatetime { get; set; }
            public System.DateTime? EndDatetime { get; set; }

            public StreamerPortalSession ToModel()
            {
                return new StreamerPortalSession
                {
                    Id = Id.ToString(),
                    StreamerId = StreamerId,
                    StreamerNickname = StreamerNickname,
                    Title = Title,
                    PushUrl = PushUrl,
                    PlayUrl = PlayUrl,
                    Status = Status,
                    CreatedAt = CreatedAt,
                    StartDatetime = StartDatetime,
                    EndDatetime = EndDatetime
                };
            }
        }
    }
}
