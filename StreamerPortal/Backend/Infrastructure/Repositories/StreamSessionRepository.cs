using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Data;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Infrastructure.Repositories
{
    public class StreamSessionRepository : IStreamSessionRepository
    {
        private readonly MongoDbContext _context;

        public StreamSessionRepository(MongoDbContext context)
        {
            _context = context;
        }

        public async Task CreateAsync(StreamSession session)
        {
            await _context.StreamSessions.InsertOneAsync(session);
        }

        public async Task<bool> ExistsByTitleNormalizedAsync(string streamerId, string titleNormalized)
        {
            var count = await _context.StreamSessions.CountDocumentsAsync(
                s => s.StreamerId == streamerId && s.TitleNormalized == titleNormalized);
            return count > 0;
        }

        public async Task<IReadOnlyList<StreamSession>> GetByStreamerAsync(string streamerId, int limit)
        {
            return await _context.StreamSessions
                .Find(s => s.StreamerId == streamerId)
                .SortByDescending(s => s.CreatedAt)
                .Limit(limit)
                .ToListAsync();
        }

        public async Task<StreamSession?> GetByStreamNameAsync(string streamName)
        {
            return await _context.StreamSessions.Find(s => s.StreamName == streamName).FirstOrDefaultAsync();
        }

        public async Task<StreamSession?> GetByIdAsync(string id)
        {
            return await _context.StreamSessions.Find(s => s.Id == id).FirstOrDefaultAsync();
        }

        public async Task UpdateAsync(StreamSession session)
        {
            var filter = Builders<StreamSession>.Filter.Eq(s => s.Id, session.Id);
            await _context.StreamSessions.ReplaceOneAsync(filter, session);
        }

        public async Task<bool> TryMarkLiveAsync(string streamName, DateTime startUtc)
        {
            var update = Builders<StreamSession>.Update
                .Set(s => s.Status, "live")
                .Set(s => s.StartDatetime, startUtc);

            var result = await _context.StreamSessions.UpdateOneAsync(
                s => s.StreamName == streamName && s.StartDatetime == null && s.Status != "end",
                update);

            if (result.ModifiedCount > 0)
            {
                return true;
            }

            var statusUpdate = Builders<StreamSession>.Update.Set(s => s.Status, "live");
            var statusResult = await _context.StreamSessions.UpdateOneAsync(
                s => s.StreamName == streamName && s.EndDatetime == null && s.Status == "new",
                statusUpdate);

            return statusResult.ModifiedCount > 0;
        }

        public async Task<bool> TryMarkEndAsync(string streamName, DateTime endUtc)
        {
            var update = Builders<StreamSession>.Update
                .Set(s => s.Status, "end")
                .Set(s => s.EndDatetime, endUtc);

            var result = await _context.StreamSessions.UpdateOneAsync(
                s => s.StreamName == streamName && s.EndDatetime == null,
                update);

            if (result.ModifiedCount > 0)
            {
                return true;
            }

            var statusUpdate = Builders<StreamSession>.Update.Set(s => s.Status, "end");
            var statusResult = await _context.StreamSessions.UpdateOneAsync(
                s => s.StreamName == streamName && s.Status != "end",
                statusUpdate);

            return statusResult.ModifiedCount > 0;
        }

        public async Task<IReadOnlyList<StreamSession>> GetByStatusAsync(string status, int limit, string? nicknameNormalized)
        {
            var filter = Builders<StreamSession>.Filter.Eq(s => s.Status, status);
            if (!string.IsNullOrWhiteSpace(nicknameNormalized))
            {
                filter = Builders<StreamSession>.Filter.And(
                    filter,
                    Builders<StreamSession>.Filter.Eq(s => s.StreamerNicknameNormalized, nicknameNormalized));
            }

            return await _context.StreamSessions
                .Find(filter)
                .SortByDescending(s => s.CreatedAt)
                .Limit(limit)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<StreamSession>> GetOverlappingRangeAsync(DateTime fromUtc, DateTime toUtc, int limit)
        {
            var filter = BuildOverlapFilter(fromUtc, toUtc);
            return await _context.StreamSessions
                .Find(filter)
                .Sort(Builders<StreamSession>.Sort
                    .Descending(s => s.StartDatetime)
                    .Descending(s => s.CreatedAt))
                .Limit(limit)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<StreamSession>> GetOverlappingRangeByStreamerAsync(string streamerId, DateTime fromUtc, DateTime toUtc, int limit)
        {
            var filter = Builders<StreamSession>.Filter.And(
                Builders<StreamSession>.Filter.Eq(s => s.StreamerId, streamerId),
                BuildOverlapFilter(fromUtc, toUtc));

            return await _context.StreamSessions
                .Find(filter)
                .Sort(Builders<StreamSession>.Sort
                    .Descending(s => s.StartDatetime)
                    .Descending(s => s.CreatedAt))
                .Limit(limit)
                .ToListAsync();
        }

        private static FilterDefinition<StreamSession> BuildOverlapFilter(DateTime fromUtc, DateTime toUtc)
        {
            return Builders<StreamSession>.Filter.And(
                Builders<StreamSession>.Filter.Ne(s => s.StartDatetime, null),
                Builders<StreamSession>.Filter.Lt(s => s.StartDatetime, toUtc),
                Builders<StreamSession>.Filter.Or(
                    Builders<StreamSession>.Filter.Eq(s => s.EndDatetime, null),
                    Builders<StreamSession>.Filter.Gt(s => s.EndDatetime, fromUtc)));
        }
    }
}
