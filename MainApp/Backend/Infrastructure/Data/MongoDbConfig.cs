using MainApp.Domain.Entities;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MainApp.Infrastructure.Data
{
    public static class MongoDbConfig
    {
        public static void RegisterClassMaps()
        {
            if (!BsonClassMap.IsClassMapRegistered(typeof(Country)))
            {
                BsonClassMap.RegisterClassMap<Country>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(c => c.Code);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(League)))
            {
                BsonClassMap.RegisterClassMap<League>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(l => l.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Venue)))
            {
                BsonClassMap.RegisterClassMap<Venue>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(v => v.Id);
                    cm.SetIgnoreExtraElements(true);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Team)))
            {
                BsonClassMap.RegisterClassMap<Team>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(t => t.Id);
                    cm.SetIgnoreExtraElements(true);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Player)))
            {
                BsonClassMap.RegisterClassMap<Player>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(p => p.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Coach)))
            {
                BsonClassMap.RegisterClassMap<Coach>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(c => c.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Standing)))
            {
                BsonClassMap.RegisterClassMap<Standing>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(s => s.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(Fixture)))
            {
                BsonClassMap.RegisterClassMap<Fixture>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(f => f.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(MatchDetails)))
            {
                BsonClassMap.RegisterClassMap<MatchDetails>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(m => m.FixtureId);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(MatchPrediction)))
            {
                BsonClassMap.RegisterClassMap<MatchPrediction>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(m => m.FixtureId);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(MatchOdds)))
            {
                BsonClassMap.RegisterClassMap<MatchOdds>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(m => m.FixtureId);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(MatchH2H)))
            {
                BsonClassMap.RegisterClassMap<MatchH2H>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(m => m.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(WorldCupDigestItem)))
            {
                BsonClassMap.RegisterClassMap<WorldCupDigestItem>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(d => d.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(NewsArticle)))
            {
                BsonClassMap.RegisterClassMap<NewsArticle>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(a => a.Id);
                    cm.SetIgnoreExtraElements(true);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(ViewerUser)))
            {
                BsonClassMap.RegisterClassMap<ViewerUser>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(u => u.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(LiveRoomComment)))
            {
                BsonClassMap.RegisterClassMap<LiveRoomComment>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(c => c.Id);
                });
            }

            if (!BsonClassMap.IsClassMapRegistered(typeof(AppSetting)))
            {
                BsonClassMap.RegisterClassMap<AppSetting>(cm =>
                {
                    cm.AutoMap();
                    cm.MapIdMember(s => s.Id);
                });
            }
        }

        /// <summary>
        /// Creates MongoDB indexes for frequently queried fields.
        /// Safe to call multiple times — CreateOneAsync is idempotent.
        /// </summary>
        public static async Task EnsureIndexesAsync(IMongoDatabase database)
        {
            // Fixtures: Date (range queries), LeagueId+Season (composite), HomeTeamId/AwayTeamId
            var fixtures = database.GetCollection<Fixture>("fixtures");
            await fixtures.Indexes.CreateManyAsync(new[]
            {
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.Date),
                    new CreateIndexOptions { Name = "idx_date", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.Date).Ascending(f => f.LeagueId),
                    new CreateIndexOptions { Name = "idx_date_league", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.Date).Ascending(f => f.HomeTeamId),
                    new CreateIndexOptions { Name = "idx_date_home_team", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.Date).Ascending(f => f.AwayTeamId),
                    new CreateIndexOptions { Name = "idx_date_away_team", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.LeagueId).Ascending(f => f.Season),
                    new CreateIndexOptions { Name = "idx_league_season", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.LeagueId).Ascending(f => f.Season).Ascending(f => f.Date),
                    new CreateIndexOptions { Name = "idx_league_season_date", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.LeagueId).Ascending(f => f.Season).Ascending(f => f.Status).Descending(f => f.Date),
                    new CreateIndexOptions { Name = "idx_league_season_status_date", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.LeagueId).Ascending(f => f.Season).Ascending(f => f.Round).Descending(f => f.Date),
                    new CreateIndexOptions { Name = "idx_league_season_round_date", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.HomeTeamId),
                    new CreateIndexOptions { Name = "idx_home_team", Background = true }),
                new CreateIndexModel<Fixture>(
                    Builders<Fixture>.IndexKeys.Ascending(f => f.AwayTeamId),
                    new CreateIndexOptions { Name = "idx_away_team", Background = true })
            });

            // Standings: LeagueId+Season
            var standings = database.GetCollection<Standing>("standings");
            await standings.Indexes.CreateManyAsync(new[]
            {
                new CreateIndexModel<Standing>(
                    Builders<Standing>.IndexKeys.Ascending(s => s.LeagueId).Ascending(s => s.Season),
                    new CreateIndexOptions { Name = "idx_league_season", Background = true }),
                new CreateIndexModel<Standing>(
                    Builders<Standing>.IndexKeys.Ascending(s => s.LeagueId),
                    new CreateIndexOptions { Name = "idx_league", Background = true })
            });

            // NewsArticles: dedup by (Language, UrlNormalized) and create a unique index to rule out duplicates.
            var news = database.GetCollection<NewsArticle>("news_articles");
            await BackfillNewsUrlNormalizedAsync(news);
            await DedupNewsByUrlNormalizedAsync(news);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Descending(x => x.PublishedAt),
                keyDoc: new BsonDocument(nameof(NewsArticle.PublishedAt), -1),
                name: "news_idx_published_at",
                unique: false);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(x => x.Language).Descending(x => x.PublishedAt),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Language), 1 },
                    { nameof(NewsArticle.PublishedAt), -1 }
                },
                name: "news_idx_lang_published_at",
                unique: false);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(x => x.Language).Ascending(x => x.UrlNormalized),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Language), 1 },
                    { nameof(NewsArticle.UrlNormalized), 1 }
                },
                name: "news_ux_lang_url_norm",
                unique: true);

            // Players: TeamId, Name (for regex search)
            var players = database.GetCollection<Player>("players");
            await players.Indexes.CreateManyAsync(new[]
            {
                new CreateIndexModel<Player>(
                    Builders<Player>.IndexKeys.Ascending(p => p.TeamId),
                    new CreateIndexOptions { Name = "idx_team", Background = true }),
                new CreateIndexModel<Player>(
                    Builders<Player>.IndexKeys.Ascending(p => p.Name),
                    new CreateIndexOptions { Name = "idx_name", Background = true })
            });

            var teams = database.GetCollection<Team>("teams");
            await teams.Indexes.CreateOneAsync(
                new CreateIndexModel<Team>(
                    Builders<Team>.IndexKeys.Ascending(t => t.Name),
                    new CreateIndexOptions { Name = "idx_name", Background = true }));

            var coaches = database.GetCollection<Coach>("coaches");
            await coaches.Indexes.CreateOneAsync(
                new CreateIndexModel<Coach>(
                    Builders<Coach>.IndexKeys.Ascending(c => c.TeamId),
                    new CreateIndexOptions { Name = "idx_team", Background = true }));

            // WorldCup digest items: LeagueId+Season+EventTime (for sorted queries)
            var digestItems = database.GetCollection<WorldCupDigestItem>("worldcup_digest_items");
            await digestItems.Indexes.CreateOneAsync(
                new CreateIndexModel<WorldCupDigestItem>(
                    Builders<WorldCupDigestItem>.IndexKeys
                        .Ascending(d => d.LeagueId)
                        .Ascending(d => d.Season)
                        .Descending(d => d.EventTime),
                    new CreateIndexOptions { Name = "idx_league_season_eventtime", Background = true }));

            // News articles: indexes for the common queries (safe: no crash when an index already exists under another name)
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(n => n.Tags).Ascending(n => n.Status).Descending(n => n.PublishedAt),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Tags), 1 },
                    { nameof(NewsArticle.Status), 1 },
                    { nameof(NewsArticle.PublishedAt), -1 }
                },
                name: "news_idx_tags_status_published",
                unique: false);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(n => n.Status).Descending(n => n.PublishedAt),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Status), 1 },
                    { nameof(NewsArticle.PublishedAt), -1 }
                },
                name: "news_idx_status_published",
                unique: false);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(n => n.Language).Ascending(n => n.Status).Descending(n => n.PublishedAt),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Language), 1 },
                    { nameof(NewsArticle.Status), 1 },
                    { nameof(NewsArticle.PublishedAt), -1 }
                },
                name: "news_idx_language_status_published",
                unique: false);
            await EnsureIndexAsync(
                news,
                Builders<NewsArticle>.IndexKeys.Ascending(n => n.Language).Ascending(n => n.Tags).Ascending(n => n.Status).Descending(n => n.PublishedAt),
                keyDoc: new BsonDocument
                {
                    { nameof(NewsArticle.Language), 1 },
                    { nameof(NewsArticle.Tags), 1 },
                    { nameof(NewsArticle.Status), 1 },
                    { nameof(NewsArticle.PublishedAt), -1 }
                },
                name: "news_idx_language_tags_status_published",
                unique: false);

            var viewerUsers = database.GetCollection<ViewerUser>("viewer_users");
            await viewerUsers.Indexes.CreateOneAsync(
                new CreateIndexModel<ViewerUser>(
                    Builders<ViewerUser>.IndexKeys.Ascending(u => u.NormalizedUsername),
                    new CreateIndexOptions { Name = "idx_normalized_username", Unique = true, Background = true }));

            var liveRoomComments = database.GetCollection<LiveRoomComment>("live_room_comments");
            await liveRoomComments.Indexes.CreateOneAsync(
                new CreateIndexModel<LiveRoomComment>(
                    Builders<LiveRoomComment>.IndexKeys.Ascending(c => c.RoomId).Descending(c => c.CreatedAtUtc),
                    new CreateIndexOptions { Name = "idx_room_created", Background = true }));
        }

        private static async Task BackfillNewsUrlNormalizedAsync(IMongoCollection<NewsArticle> news)
        {
            // Set UrlNormalized = normalized(Url) on records that do not have it yet.
            var filterMissing =
                Builders<NewsArticle>.Filter.Or(
                    Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.UrlNormalized), false),
                    Builders<NewsArticle>.Filter.Eq(x => x.UrlNormalized, string.Empty));

            // Avoid the update pipeline (for compatibility); process in small batches.
            var cursor = await news.Find(filterMissing).Project(x => new { x.Id, x.Url, x.Language, x.UrlNormalized }).Limit(5000).ToListAsync();
            if (cursor.Count == 0) return;

            var updates = new List<WriteModel<NewsArticle>>(cursor.Count);
            foreach (var doc in cursor)
            {
                var urlNorm = NormalizeNewsUrl(doc.Url);
                if (string.IsNullOrWhiteSpace(urlNorm)) continue;

                var f = Builders<NewsArticle>.Filter.Eq(x => x.Id, doc.Id);
                var u = Builders<NewsArticle>.Update.Set(x => x.UrlNormalized, urlNorm);
                updates.Add(new UpdateOneModel<NewsArticle>(f, u));
            }

            if (updates.Count > 0)
            {
                await news.BulkWriteAsync(updates, new BulkWriteOptions { IsOrdered = false });
            }
        }

        private static async Task DedupNewsByUrlNormalizedAsync(IMongoCollection<NewsArticle> news)
        {
            // Find duplicate groups by (Language, UrlNormalized)
            var pipeline = new[]
            {
                new BsonDocument("$match", new BsonDocument
                {
                    {
                        "UrlNormalized",
                        new BsonDocument
                        {
                            { "$exists", true },
                            { "$ne", "" }
                        }
                    }
                }),
                new BsonDocument("$group", new BsonDocument
                {
                    { "_id", new BsonDocument { { "lang", "$Language" }, { "url", "$UrlNormalized" } } },
                    { "ids", new BsonDocument("$push", "$_id") },
                    { "count", new BsonDocument("$sum", 1) }
                }),
                new BsonDocument("$match", new BsonDocument("count", new BsonDocument("$gt", 1))),
                new BsonDocument("$limit", 5000)
            };

            var groups = await news.Aggregate<BsonDocument>(pipeline).ToListAsync();
            if (groups.Count == 0) return;

            foreach (var g in groups)
            {
                var ids = g["ids"].AsBsonArray.Select(x => x.AsString).ToList();
                if (ids.Count <= 1) continue;

                var docs = await news.Find(Builders<NewsArticle>.Filter.In(x => x.Id, ids)).ToListAsync();
                if (docs.Count <= 1) continue;

                // Choose the document to keep: prefer done, with ContentBlocks, and the latest UpdatedAt.
                var keep = docs
                    .OrderByDescending(d => string.Equals(d.Status, "done", StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(d => d.ContentBlocks != null && d.ContentBlocks.Count > 0)
                    .ThenByDescending(d => d.UpdatedAt)
                    .First();

                var keepId = keep.Id;
                var toDelete = docs.Where(d => d.Id != keepId).Select(d => d.Id).ToList();

                // Merge tags (union) and keep the best ImageUrl/Excerpt/ContentBlocks.
                var mergedTags = new HashSet<string>(keep.Tags ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (var d in docs)
                {
                    if (d.Tags != null)
                    {
                        foreach (var t in d.Tags) mergedTags.Add(t);
                    }
                }

                var bestImageUrl = keep.ImageUrl;
                if (string.IsNullOrWhiteSpace(bestImageUrl))
                {
                    bestImageUrl = docs.Select(x => x.ImageUrl).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
                }

                var bestExcerpt = keep.Excerpt;
                if (string.IsNullOrWhiteSpace(bestExcerpt))
                {
                    bestExcerpt = docs.Select(x => x.Excerpt).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
                }

                var bestBlocks = keep.ContentBlocks;
                if ((bestBlocks == null || bestBlocks.Count == 0))
                {
                    bestBlocks = docs.Select(x => x.ContentBlocks).FirstOrDefault(x => x != null && x.Count > 0) ?? new List<NewsContentBlock>();
                }

                var bestText = keep.ContentText;
                if (string.IsNullOrWhiteSpace(bestText))
                {
                    bestText = docs.Select(x => x.ContentText).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
                }

                var update = Builders<NewsArticle>.Update
                    .Set(x => x.Tags, mergedTags.ToList())
                    .Set(x => x.ImageUrl, bestImageUrl)
                    .Set(x => x.Excerpt, bestExcerpt)
                    .Set(x => x.ContentBlocks, bestBlocks)
                    .Set(x => x.ContentText, bestText);

                await news.UpdateOneAsync(Builders<NewsArticle>.Filter.Eq(x => x.Id, keepId), update);

                if (toDelete.Count > 0)
                {
                    await news.DeleteManyAsync(Builders<NewsArticle>.Filter.In(x => x.Id, toDelete));
                }
            }
        }

        private static string NormalizeNewsUrl(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            input = input.Trim().Trim('`', '"', '\'');
            if (input.StartsWith("//", StringComparison.Ordinal))
            {
                input = "https:" + input;
            }
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri)) return input;

            var builder = new UriBuilder(uri) { Fragment = string.Empty };
            if (!string.IsNullOrWhiteSpace(builder.Query))
            {
                var kept = new List<(string Key, string Value)>();
                var query = builder.Query.TrimStart('?');
                foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var idx = part.IndexOf('=');
                    var key = idx >= 0 ? part.Substring(0, idx) : part;
                    var value = idx >= 0 ? part.Substring(idx + 1) : string.Empty;
                    key = Uri.UnescapeDataString(key);

                    if (key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("fbclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("gclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("yclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("ref", StringComparison.OrdinalIgnoreCase)) continue;

                    kept.Add((key, Uri.UnescapeDataString(value)));
                }

                builder.Query = kept.Count == 0
                    ? string.Empty
                    : string.Join("&", kept.Select(kv =>
                        $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
            }

            return builder.Uri.ToString();
        }

        private static async Task EnsureIndexAsync<T>(
            IMongoCollection<T> collection,
            IndexKeysDefinition<T> keys,
            BsonDocument keyDoc,
            string name,
            bool unique)
        {
            // Skip if an index with the same key+unique already exists.
            var existing = await collection.Indexes.List().ToListAsync();

            var nameExists = existing.Any(d => d.TryGetValue("name", out var n) && n.IsString && n.AsString == name);
            foreach (var idx in existing)
            {
                if (!idx.TryGetValue("key", out var k) || !k.IsBsonDocument) continue;
                var kdoc = k.AsBsonDocument;
                if (!kdoc.Equals(keyDoc)) continue;

                var isUnique = idx.TryGetValue("unique", out var u) && u.IsBoolean && u.AsBoolean;
                if (isUnique == unique)
                {
                    return;
                }
            }

            // If the name exists with a different key, rename to avoid a crash (the key stays correct).
            var finalName = name;
            if (nameExists)
            {
                finalName = $"{name}_v2";
            }

            var options = new CreateIndexOptions { Name = finalName, Unique = unique, Background = true };
            await collection.Indexes.CreateOneAsync(new CreateIndexModel<T>(keys, options));
        }
    }
}
