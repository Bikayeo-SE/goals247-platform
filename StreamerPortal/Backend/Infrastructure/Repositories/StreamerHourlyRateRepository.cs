using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Data;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Infrastructure.Repositories
{
    public class StreamerHourlyRateRepository : IStreamerHourlyRateRepository
    {
        private readonly MongoDbContext _context;

        public StreamerHourlyRateRepository(MongoDbContext context)
        {
            _context = context;
        }

        public async Task CreateAsync(StreamerHourlyRate rate)
        {
            await _context.StreamerHourlyRates.InsertOneAsync(rate);
        }

        public async Task<bool> ExistsByEffectiveFromAsync(string streamerId, DateTime effectiveFromUtc)
        {
            var count = await _context.StreamerHourlyRates.CountDocumentsAsync(
                r => r.StreamerId == streamerId && r.EffectiveFromUtc == effectiveFromUtc);
            return count > 0;
        }

        public async Task<IReadOnlyList<StreamerHourlyRate>> GetByStreamerAsync(string streamerId, int limit)
        {
            return await _context.StreamerHourlyRates
                .Find(r => r.StreamerId == streamerId)
                .SortByDescending(r => r.EffectiveFromUtc)
                .Limit(limit)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<StreamerHourlyRate>> GetByStreamersUpToAsync(IReadOnlyList<string> streamerIds, DateTime toUtc)
        {
            if (streamerIds == null || streamerIds.Count == 0)
            {
                return Array.Empty<StreamerHourlyRate>();
            }

            var filter = Builders<StreamerHourlyRate>.Filter.And(
                Builders<StreamerHourlyRate>.Filter.In(r => r.StreamerId, streamerIds),
                Builders<StreamerHourlyRate>.Filter.Lte(r => r.EffectiveFromUtc, toUtc));

            return await _context.StreamerHourlyRates
                .Find(filter)
                .Sort(Builders<StreamerHourlyRate>.Sort
                    .Ascending(r => r.StreamerId)
                    .Ascending(r => r.EffectiveFromUtc))
                .ToListAsync();
        }
    }
}

