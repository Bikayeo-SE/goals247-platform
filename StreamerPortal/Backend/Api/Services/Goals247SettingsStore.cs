using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Api.Services
{
    public sealed class Goals247SettingsStore
    {
        public const string ViewerActivationDelayDaysKey = "viewer_activation_delay_days";

        private readonly IMongoCollection<AppSettingDoc> _settings;

        public Goals247SettingsStore(IConfiguration configuration)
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
            _settings = db.GetCollection<AppSettingDoc>("app_settings");
        }

        public async Task<int> GetViewerActivationDelayDaysAsync(int fallback = 0)
        {
            var doc = await _settings.Find(x => x.Id == ViewerActivationDelayDaysKey).FirstOrDefaultAsync();
            if (doc?.IntValue is null) return Math.Max(0, fallback);
            return Math.Max(0, doc.IntValue.Value);
        }

        public async Task<int> SetViewerActivationDelayDaysAsync(int days)
        {
            if (days < 0) throw new ArgumentException("days must be >= 0");

            var now = DateTime.UtcNow;
            var doc = new AppSettingDoc
            {
                Id = ViewerActivationDelayDaysKey,
                IntValue = days,
                UpdatedAtUtc = now
            };

            await _settings.ReplaceOneAsync(x => x.Id == doc.Id, doc, new ReplaceOptions { IsUpsert = true });
            return days;
        }

        private sealed class AppSettingDoc
        {
            [BsonId]
            public string Id { get; set; } = string.Empty;

            public int? IntValue { get; set; }

            public DateTime UpdatedAtUtc { get; set; }
        }
    }
}

