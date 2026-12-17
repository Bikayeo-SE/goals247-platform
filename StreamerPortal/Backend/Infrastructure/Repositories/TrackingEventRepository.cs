using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Data;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Globalization;

namespace Infrastructure.Repositories
{
    public class TrackingEventRepository : ITrackingEventRepository
    {
        private readonly MongoDbContext _context;

        public TrackingEventRepository(MongoDbContext context)
        {
            _context = context;
        }

        public async Task CreateAsync(TrackingEvent trackingEvent)
        {
            await _context.TrackingEvents.InsertOneAsync(trackingEvent);
        }

        public async Task<long> CountAsync(DateTime fromUtc, DateTime toUtc, string? eventType = null)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            if (!string.IsNullOrWhiteSpace(eventType))
            {
                filter &= Builders<TrackingEvent>.Filter.Eq(x => x.EventType, eventType);
            }

            return await _context.TrackingEvents.CountDocumentsAsync(filter);
        }

        public async Task<long> CountUniqueVisitorsAsync(DateTime fromUtc, DateTime toUtc, bool authenticatedOnly = false)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            if (authenticatedOnly)
            {
                filter &= Builders<TrackingEvent>.Filter.Eq(x => x.IsAuthenticated, true);
            }

            return await CountDistinctNonEmptyAsync(filter, nameof(TrackingEvent.VisitorId));
        }

        public async Task<long> CountUniqueSessionsAsync(DateTime fromUtc, DateTime toUtc)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            return await CountDistinctNonEmptyAsync(filter, nameof(TrackingEvent.SessionId));
        }

        public async Task<long> CountOnlineVisitorsAsync(DateTime sinceUtc)
        {
            var filter = Builders<TrackingEvent>.Filter.Gte(x => x.CreatedAtUtc, sinceUtc) &
                         Builders<TrackingEvent>.Filter.In(x => x.EventType, new[] { "session_start", "page_view", "heartbeat" }) &
                         Builders<TrackingEvent>.Filter.Eq(x => x.SourceApp, "mainapp");

            return await CountDistinctNonEmptyAsync(filter, nameof(TrackingEvent.VisitorId));
        }

        public async Task<IReadOnlyList<TrackingTopPageRow>> GetTopPagesAsync(DateTime fromUtc, DateTime toUtc, int limit)
        {
            var safeLimit = Math.Clamp(limit, 1, 50);
            var filter = BuildRangeFilter(fromUtc, toUtc) &
                         Builders<TrackingEvent>.Filter.Eq(x => x.EventType, "page_view") &
                         Builders<TrackingEvent>.Filter.Ne(x => x.Path, null) &
                         Builders<TrackingEvent>.Filter.Ne(x => x.Path, string.Empty);

            var rows = await _context.TrackingEvents
                .Aggregate()
                .Match(filter)
                .Group(new BsonDocument
                {
                    { "_id", "$Path" },
                    { "views", new BsonDocument("$sum", 1) },
                    { "visitorIds", new BsonDocument("$addToSet", "$VisitorId") },
                    { "lastSeenUtc", new BsonDocument("$max", "$CreatedAtUtc") }
                })
                .Project(new BsonDocument
                {
                    { "_id", 0 },
                    { "path", "$_id" },
                    { "views", 1 },
                    { "uniqueVisitors", BuildUniqueSetCountExpression("visitorIds") },
                    { "lastSeenUtc", 1 }
                })
                .Sort(new BsonDocument
                {
                    { "views", -1 },
                    { "path", 1 }
                })
                .Limit(safeLimit)
                .ToListAsync();

            return rows
                .Select(x => new TrackingTopPageRow
                {
                    Path = ReadString(x, "path"),
                    Views = ReadInt64(x, "views"),
                    UniqueVisitors = ReadInt64(x, "uniqueVisitors"),
                    LastSeenUtc = ReadDateTime(x, "lastSeenUtc")
                })
                .ToList();
        }

        public async Task<IReadOnlyList<TrackingCountryRow>> GetCountriesAsync(DateTime fromUtc, DateTime toUtc, int limit)
        {
            var safeLimit = Math.Clamp(limit, 1, 50);
            var filter = BuildRangeFilter(fromUtc, toUtc) &
                         Builders<TrackingEvent>.Filter.Ne(x => x.CountryCode, null) &
                         Builders<TrackingEvent>.Filter.Ne(x => x.CountryCode, string.Empty);

            var rows = await _context.TrackingEvents
                .Aggregate()
                .Match(filter)
                .Group(new BsonDocument
                {
                    {
                        "_id",
                        new BsonDocument
                        {
                            { "countryCode", "$CountryCode" },
                            { "countryName", new BsonDocument("$ifNull", new BsonArray { "$CountryName", "$CountryCode" }) }
                        }
                    },
                    { "events", new BsonDocument("$sum", 1) },
                    { "visitorIds", new BsonDocument("$addToSet", "$VisitorId") },
                    { "lastSeenUtc", new BsonDocument("$max", "$CreatedAtUtc") }
                })
                .Project(new BsonDocument
                {
                    { "_id", 0 },
                    { "countryCode", "$_id.countryCode" },
                    { "countryName", "$_id.countryName" },
                    { "events", 1 },
                    { "uniqueVisitors", BuildUniqueSetCountExpression("visitorIds") },
                    { "lastSeenUtc", 1 }
                })
                .Sort(new BsonDocument
                {
                    { "uniqueVisitors", -1 },
                    { "events", -1 },
                    { "countryName", 1 }
                })
                .Limit(safeLimit)
                .ToListAsync();

            return rows
                .Select(x => new TrackingCountryRow
                {
                    CountryCode = ReadString(x, "countryCode"),
                    CountryName = ReadString(x, "countryName"),
                    Events = ReadInt64(x, "events"),
                    UniqueVisitors = ReadInt64(x, "uniqueVisitors"),
                    LastSeenUtc = ReadDateTime(x, "lastSeenUtc")
                })
                .ToList();
        }

        public async Task<IReadOnlyList<TrackingEventTypeCountRow>> GetEventTypeCountsAsync(DateTime fromUtc, DateTime toUtc, int limit)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            var rows = await _context.TrackingEvents
                .Aggregate()
                .Match(filter)
                .Match(BuildNonEmptyFieldFilter(nameof(TrackingEvent.EventType)))
                .Group(new BsonDocument
                {
                    { "_id", "$EventType" },
                    { "count", new BsonDocument("$sum", 1) }
                })
                .Project(new BsonDocument
                {
                    { "_id", 0 },
                    { "eventType", "$_id" },
                    { "count", 1 }
                })
                .Sort(new BsonDocument
                {
                    { "count", -1 },
                    { "eventType", 1 }
                })
                .Limit(Math.Clamp(limit, 1, 20))
                .ToListAsync();

            return rows
                .Select(x => new TrackingEventTypeCountRow
                {
                    EventType = ReadString(x, "eventType"),
                    Count = ReadInt64(x, "count")
                })
                .ToList();
        }

        public async Task<IReadOnlyList<TrackingDailySummaryRow>> GetDailySummariesAsync(DateTime fromUtc, DateTime toUtc)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            var rows = await _context.TrackingEvents
                .Aggregate()
                .Match(filter)
                .Group(new BsonDocument
                {
                    {
                        "_id",
                        new BsonDocument("$dateToString", new BsonDocument
                        {
                            { "format", "%Y-%m-%d" },
                            { "date", "$CreatedAtUtc" },
                            { "timezone", "UTC" }
                        })
                    },
                    {
                        "pageViews",
                        new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray
                        {
                            new BsonDocument("$eq", new BsonArray { "$EventType", "page_view" }),
                            1,
                            0
                        }))
                    },
                    {
                        "sessions",
                        new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray
                        {
                            new BsonDocument("$eq", new BsonArray { "$EventType", "session_start" }),
                            1,
                            0
                        }))
                    },
                    { "visitorIds", new BsonDocument("$addToSet", "$VisitorId") }
                })
                .Project(new BsonDocument
                {
                    { "_id", 0 },
                    { "dayUtc", "$_id" },
                    { "pageViews", 1 },
                    { "sessions", 1 },
                    { "uniqueVisitors", BuildUniqueSetCountExpression("visitorIds") }
                })
                .Sort(new BsonDocument("dayUtc", 1))
                .ToListAsync();

            return rows
                .Select(x => new TrackingDailySummaryRow
                {
                    DayUtc = ReadUtcDateOnly(x, "dayUtc"),
                    PageViews = ReadInt64(x, "pageViews"),
                    Sessions = ReadInt64(x, "sessions"),
                    UniqueVisitors = ReadInt64(x, "uniqueVisitors")
                })
                .ToList();
        }

        public async Task<IReadOnlyList<TrackingRecentEventRow>> GetRecentEventsAsync(DateTime fromUtc, DateTime toUtc, int limit)
        {
            var filter = BuildRangeFilter(fromUtc, toUtc);
            return await _context.TrackingEvents
                .Find(filter)
                .SortByDescending(x => x.CreatedAtUtc)
                .Limit(Math.Clamp(limit, 1, 100))
                .Project(x => new TrackingRecentEventRow
                {
                    EventType = x.EventType,
                    Path = x.Path,
                    UserRole = x.UserRole,
                    Username = x.Username,
                    CountryCode = x.CountryCode,
                    CountryName = x.CountryName,
                    CreatedAtUtc = x.CreatedAtUtc
                })
                .ToListAsync();
        }

        private static FilterDefinition<TrackingEvent> BuildRangeFilter(DateTime fromUtc, DateTime toUtc)
        {
            return Builders<TrackingEvent>.Filter.Gte(x => x.CreatedAtUtc, fromUtc) &
                   Builders<TrackingEvent>.Filter.Lt(x => x.CreatedAtUtc, toUtc) &
                   Builders<TrackingEvent>.Filter.Eq(x => x.SourceApp, "mainapp");
        }

        private async Task<long> CountDistinctNonEmptyAsync(FilterDefinition<TrackingEvent> filter, string fieldName)
        {
            var countDocument = await _context.TrackingEvents
                .Aggregate()
                .Match(filter)
                .Match(BuildNonEmptyFieldFilter(fieldName))
                .Group(new BsonDocument("_id", $"${fieldName}"))
                .Group(new BsonDocument
                {
                    { "_id", 1 },
                    { "count", new BsonDocument("$sum", 1) }
                })
                .FirstOrDefaultAsync();

            return countDocument == null ? 0 : ReadInt64(countDocument, "count");
        }

        private static FilterDefinition<TrackingEvent> BuildNonEmptyFieldFilter(string fieldName)
        {
            return new BsonDocumentFilterDefinition<TrackingEvent>(
                new BsonDocument(fieldName, new BsonDocument("$nin", new BsonArray { string.Empty, BsonNull.Value })));
        }

        private static BsonDocument BuildUniqueSetCountExpression(string setFieldName)
        {
            return new("$size", new BsonDocument("$setDifference", new BsonArray
            {
                $"${setFieldName}",
                new BsonArray { string.Empty, BsonNull.Value }
            }));
        }

        private static string ReadString(BsonDocument document, string fieldName)
        {
            return document.TryGetValue(fieldName, out var value) && value.IsString
                ? value.AsString
                : string.Empty;
        }

        private static long ReadInt64(BsonDocument document, string fieldName)
        {
            if (!document.TryGetValue(fieldName, out var value) || value.IsBsonNull)
            {
                return 0;
            }

            return value.BsonType switch
            {
                BsonType.Int32 => value.AsInt32,
                BsonType.Int64 => value.AsInt64,
                BsonType.Double => (long)value.AsDouble,
                BsonType.Decimal128 => (long)value.AsDecimal128,
                _ => 0
            };
        }

        private static DateTime ReadDateTime(BsonDocument document, string fieldName)
        {
            if (!document.TryGetValue(fieldName, out var value) || value.IsBsonNull)
            {
                return DateTime.MinValue;
            }

            return value.ToUniversalTime();
        }

        private static DateTime ReadUtcDateOnly(BsonDocument document, string fieldName)
        {
            var value = ReadString(document, fieldName);
            if (string.IsNullOrWhiteSpace(value))
            {
                return DateTime.MinValue;
            }

            return DateTime.SpecifyKind(
                DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateTimeKind.Utc);
        }
    }
}
