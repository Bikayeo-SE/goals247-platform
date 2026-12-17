using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Api.Services
{
    public sealed class Goals247ViewerUserStore
    {
        private readonly IMongoCollection<ViewerUserDoc> _users;

        public Goals247ViewerUserStore(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("MongoDb");
            if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("MongoDb connection string missing");

            // Prefer the new config key, but keep backward compatibility.
            var dbName =
                (configuration["Goals247Mongo:DatabaseName"] ??
                 configuration["Football247Mongo:DatabaseName"] ??
                 "football247").Trim();
            if (string.IsNullOrWhiteSpace(dbName)) dbName = "football247";

            var client = new MongoClient(connectionString);
            var db = client.GetDatabase(dbName);
            _users = db.GetCollection<ViewerUserDoc>("viewer_users");
        }

        public async Task<(IReadOnlyList<ViewerUserRow> Items, long Total)> SearchAsync(string? q, bool? isActive, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var filter = Builders<ViewerUserDoc>.Filter.Empty;

            if (isActive.HasValue)
            {
                filter &= Builders<ViewerUserDoc>.Filter.Eq(x => x.IsActive, isActive.Value);
            }

            var normalized = Normalize(q);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                var escaped = Regex.Escape(normalized);
                filter &= Builders<ViewerUserDoc>.Filter.Regex(
                    x => x.NormalizedUsername,
                    new BsonRegularExpression(escaped, "i"));
            }

            var skip = (page - 1) * pageSize;
            var total = await _users.CountDocumentsAsync(filter);

            var docs = await _users
                .Find(filter)
                .SortByDescending(x => x.CreatedAtUtc)
                .Skip(skip)
                .Limit(pageSize)
                .Project(x => new ViewerUserRow
                {
                    Id = x.Id,
                    Username = x.Username,
                    Name = x.Name,
                    PhoneNumber = x.PhoneNumber,
                    CreatedAtUtc = x.CreatedAtUtc,
                    IsActive = x.IsActive,
                    ActivatedAtUtc = x.ActivatedAtUtc
                })
                .ToListAsync();

            return (docs, total);
        }

        public async Task<ViewerUserRow?> SetActiveAsync(string id, bool isActive)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            var now = DateTime.UtcNow;

            var update = isActive
                ? Builders<ViewerUserDoc>.Update
                    .Set(x => x.IsActive, true)
                    .Set(x => x.ActivatedAtUtc, now)
                : Builders<ViewerUserDoc>.Update
                    .Set(x => x.IsActive, false)
                    .Set(x => x.ActivatedAtUtc, (DateTime?)null);

            var options = new FindOneAndUpdateOptions<ViewerUserDoc, ViewerUserRow>
            {
                ReturnDocument = ReturnDocument.After,
                Projection = Builders<ViewerUserDoc>.Projection.Expression(x => new ViewerUserRow
                {
                    Id = x.Id,
                    Username = x.Username,
                    Name = x.Name,
                    PhoneNumber = x.PhoneNumber,
                    CreatedAtUtc = x.CreatedAtUtc,
                    IsActive = x.IsActive,
                    ActivatedAtUtc = x.ActivatedAtUtc
                })
            };

            return await _users.FindOneAndUpdateAsync(x => x.Id == id, update, options);
        }

        private static string Normalize(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            return input.Trim().ToLowerInvariant();
        }

        private sealed class ViewerUserDoc
        {
            [BsonId]
            [BsonRepresentation(BsonType.String)]
            public string Id { get; set; } = Guid.NewGuid().ToString();

            public string Username { get; set; } = string.Empty;
            public string NormalizedUsername { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string PasswordHash { get; set; } = string.Empty;
            public string? PhoneNumber { get; set; }
            public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
            public bool IsActive { get; set; }
            public DateTime? ActivatedAtUtc { get; set; }
        }

        public sealed class ViewerUserRow
        {
            public string Id { get; set; } = string.Empty;
            public string Username { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string? PhoneNumber { get; set; }
            public DateTime CreatedAtUtc { get; set; }
            public bool IsActive { get; set; }
            public DateTime? ActivatedAtUtc { get; set; }
        }
    }
}

