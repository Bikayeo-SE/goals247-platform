using System;
using System.Collections.Generic;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MongoDB.Driver;
using System.Threading.Tasks;

namespace MainApp.Infrastructure.Data
{
    public class SyncTrackingRepository : ISyncTrackingRepository
    {
        private readonly IMongoCollection<SyncTracking> _collection;

        public SyncTrackingRepository(IMongoDatabase database)
        {
            _collection = database.GetCollection<SyncTracking>("sync_tracking");
        }

        public async Task<SyncTracking?> GetAsync(string dataType, int leagueId, int season)
        {
            var id = MakeId(dataType, leagueId, season);
            return await _collection.Find(x => x.Id == id).FirstOrDefaultAsync();
        }

        public async Task<IEnumerable<SyncTracking>> GetByTypeAsync(string dataType)
        {
            return await _collection.Find(x => x.DataType == dataType).ToListAsync();
        }

        public async Task<IEnumerable<SyncTracking>> GetPendingByTypeAsync(string dataType)
        {
            var filter = Builders<SyncTracking>.Filter.And(
                Builders<SyncTracking>.Filter.Eq(x => x.DataType, dataType),
                Builders<SyncTracking>.Filter.In(x => x.Status, new[] { "started", "failed" })
            );
            return await _collection.Find(filter).ToListAsync();
        }

        public async Task UpsertAsync(SyncTracking tracking)
        {
            tracking.Id = MakeId(tracking.DataType, tracking.LeagueId, tracking.Season);
            tracking.LastSyncAt = DateTime.UtcNow;
            var options = new ReplaceOptions { IsUpsert = true };
            await _collection.ReplaceOneAsync(x => x.Id == tracking.Id, tracking, options);
        }

        public async Task MarkStartedAsync(string dataType, int leagueId, int season)
        {
            var id = MakeId(dataType, leagueId, season);
            var now = DateTime.UtcNow;

            var update = Builders<SyncTracking>.Update
                .SetOnInsert(x => x.DataType, dataType)
                .SetOnInsert(x => x.LeagueId, leagueId)
                .SetOnInsert(x => x.Season, season)
                .Set(x => x.Status, "started")
                .Set(x => x.StartedAt, now)
                .Set(x => x.LastSyncAt, now)
                .Inc(x => x.RetryCount, 1)
                .Unset(x => x.Error);

            await _collection.UpdateOneAsync(
                x => x.Id == id,
                update,
                new UpdateOptions { IsUpsert = true });
        }

        public async Task MarkDoneAsync(string dataType, int leagueId, int season)
        {
            var id = MakeId(dataType, leagueId, season);
            var now = DateTime.UtcNow;

            var update = Builders<SyncTracking>.Update
                .Set(x => x.Status, "done")
                .Set(x => x.CompletedAt, now)
                .Set(x => x.LastSyncAt, now)
                .Unset(x => x.Error);

            await _collection.UpdateOneAsync(x => x.Id == id, update);
        }

        public async Task MarkFailedAsync(string dataType, int leagueId, int season, string error)
        {
            var id = MakeId(dataType, leagueId, season);
            var now = DateTime.UtcNow;

            var update = Builders<SyncTracking>.Update
                .Set(x => x.Status, "failed")
                .Set(x => x.LastSyncAt, now)
                .Set(x => x.Error, error);

            await _collection.UpdateOneAsync(x => x.Id == id, update);
        }

        private static string MakeId(string dataType, int leagueId, int season)
        {
            return $"{dataType}_{leagueId}_{season}";
        }
    }
}
