using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace MainApp.Infrastructure.Data.Repositories
{
    public class LeagueRepository : MongoRepository<League>, ILeagueRepository
    {
        public LeagueRepository(IMongoDatabase database) : base(database, "leagues") { }

        public Task UpsertAsync(League league) => base.UpsertAsync(league.Id, league);
        Task<League> ILeagueRepository.GetByIdAsync(int id) => base.GetByIdAsync(id);
        Task<IEnumerable<League>> ILeagueRepository.GetAllAsync() => base.GetAllAsync();
        public async Task<IEnumerable<League>> GetByIdsAsync(IEnumerable<int> ids) 
        {
            return await base.GetByIdsAsync(System.Linq.Enumerable.Cast<object>(ids));
        }
    }

    public class TeamRepository : MongoRepository<Team>, ITeamRepository
    {
        public TeamRepository(IMongoDatabase database) : base(database, "teams") { }

        public Task UpsertAsync(Team team) => base.UpsertAsync(team.Id, team);
        Task<Team> ITeamRepository.GetByIdAsync(int id) => base.GetByIdAsync(id);
        Task<IEnumerable<Team>> ITeamRepository.GetAllAsync() => base.GetAllAsync();
        public async Task<IEnumerable<Team>> GetByIdsAsync(IEnumerable<int> ids) 
        {
            return await base.GetByIdsAsync(System.Linq.Enumerable.Cast<object>(ids));
        }
    }

    public class CountryRepository : MongoRepository<Country>, ICountryRepository
    {
        public CountryRepository(IMongoDatabase database) : base(database, "countries") { }

        public Task UpsertAsync(Country country) => base.UpsertAsync(country.Code, country);
        public async Task<Country> GetByIdAsync(string code) => await base.GetByIdAsync(code);
        Task<IEnumerable<Country>> ICountryRepository.GetAllAsync() => base.GetAllAsync();
    }

    public class VenueRepository : MongoRepository<Venue>, IVenueRepository
    {
        public VenueRepository(IMongoDatabase database) : base(database, "venues") { }

        public Task UpsertAsync(Venue venue) => base.UpsertAsync(venue.Id, venue);
        Task<Venue> IVenueRepository.GetByIdAsync(int id) => base.GetByIdAsync(id);
        public async Task<IEnumerable<Venue>> GetByIdsAsync(IEnumerable<int> ids)
        {
            return await base.GetByIdsAsync(System.Linq.Enumerable.Cast<object>(ids));
        }
    }

    public class PlayerRepository : MongoRepository<Player>, IPlayerRepository
    {
        public PlayerRepository(IMongoDatabase database) : base(database, "players") { }

        public Task UpsertAsync(Player player) => base.UpsertAsync(player.Id, player);
        public async Task<Player> GetByIdAsync(int id) => await base.GetByIdAsync(id);
        public new async Task<IEnumerable<Player>> GetAllAsync() => await base.GetAllAsync();
        public async Task<IEnumerable<Player>> GetTopAsync(int limit)
        {
            var safeLimit = limit <= 0 ? 50 : Math.Min(limit, 200);
            return await _collection.Find(_ => true).Limit(safeLimit).ToListAsync();
        }

        public async Task<IEnumerable<Player>> GetByTeamIdAsync(int teamId)
        {
            var filter = Builders<Player>.Filter.Eq(p => p.TeamId, teamId);
            return await _collection.Find(filter).Limit(200).ToListAsync();
        }

        public async Task<IEnumerable<Player>> SearchAsync(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Array.Empty<Player>();
            var filter = Builders<Player>.Filter.Regex(p => p.Name, new MongoDB.Bson.BsonRegularExpression(query, "i"));
            return await _collection.Find(filter).Limit(200).ToListAsync();
        }
    }

    public class FixtureRepository : MongoRepository<Fixture>, IFixtureRepository
    {
        public FixtureRepository(IMongoDatabase database) : base(database, "fixtures") { }
        private static readonly string[] FinishedStatuses = { "FT", "AET", "PEN" };

        public async Task<long> CountFinishedByLeagueAndSeasonAsync(int leagueId, int season)
        {
            if (leagueId <= 0 || season <= 0) return 0;

            var filter =
                Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId) &
                Builders<Fixture>.Filter.Eq(f => f.Season, season) &
                Builders<Fixture>.Filter.In(f => f.Status, FinishedStatuses);

            return await _collection.CountDocumentsAsync(filter);
        }

        public async Task<DateTime?> GetEarliestFixtureDateUtcByLeagueAndSeasonAsync(int leagueId, int season)
        {
            if (leagueId <= 0 || season <= 0) return null;

            var filter =
                Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId) &
                Builders<Fixture>.Filter.Eq(f => f.Season, season);

            var dates = await _collection
                .Find(filter)
                .SortBy(f => f.Date)
                .Project(f => f.Date)
                .Limit(1)
                .ToListAsync();

            return dates.Count > 0 ? dates[0] : (DateTime?)null;
        }

        public async Task<IEnumerable<Fixture>> GetByDateAsync(DateTime date)
        {
            var start = date.Date;
            var end = start.AddDays(1);
            return await _collection.Find(f => f.Date >= start && f.Date < end).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetByDateFilteredAsync(DateTime date, int? leagueId, int? teamId)
        {
            var start = date.Date;
            var end = start.AddDays(1);

            var filter = Builders<Fixture>.Filter.And(
                Builders<Fixture>.Filter.Gte(f => f.Date, start),
                Builders<Fixture>.Filter.Lt(f => f.Date, end)
            );

            if (leagueId.HasValue && leagueId.Value > 0)
            {
                filter &= Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId.Value);
            }

            if (teamId.HasValue && teamId.Value > 0)
            {
                filter &= Builders<Fixture>.Filter.Or(
                    Builders<Fixture>.Filter.Eq(f => f.HomeTeamId, teamId.Value),
                    Builders<Fixture>.Filter.Eq(f => f.AwayTeamId, teamId.Value)
                );
            }

            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetByDateRangeAsync(DateTime start, DateTime end)
        {
            var filter = Builders<Fixture>.Filter.And(
                Builders<Fixture>.Filter.Gte(f => f.Date, start),
                Builders<Fixture>.Filter.Lte(f => f.Date, end)
            );
            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetByDateRangeFilteredAsync(DateTime start, DateTime end, int? leagueId, int? teamId)
        {
            var filter = Builders<Fixture>.Filter.And(
                Builders<Fixture>.Filter.Gte(f => f.Date, start),
                Builders<Fixture>.Filter.Lte(f => f.Date, end)
            );

            if (leagueId.HasValue && leagueId.Value > 0)
            {
                filter &= Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId.Value);
            }

            if (teamId.HasValue && teamId.Value > 0)
            {
                filter &= Builders<Fixture>.Filter.Or(
                    Builders<Fixture>.Filter.Eq(f => f.HomeTeamId, teamId.Value),
                    Builders<Fixture>.Filter.Eq(f => f.AwayTeamId, teamId.Value)
                );
            }

            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetByLeagueSeasonAndDateRangeAsync(int leagueId, int season, DateTime start, DateTime end)
        {
            var filter = Builders<Fixture>.Filter.And(
                Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId),
                Builders<Fixture>.Filter.Eq(f => f.Season, season),
                Builders<Fixture>.Filter.Gte(f => f.Date, start),
                Builders<Fixture>.Filter.Lte(f => f.Date, end)
            );
            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            var filter = Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId) &
                         Builders<Fixture>.Filter.Eq(f => f.Season, season);

            return await _collection.Find(filter).ToListAsync();
        }

        public async Task<Fixture?> GetLatestFinishedByRoundRegexAsync(int leagueId, int season, string includeRegex, string? excludeRegex = null)
        {
            var filter = Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId) &
                         Builders<Fixture>.Filter.Eq(f => f.Season, season) &
                         Builders<Fixture>.Filter.In(f => f.Status, FinishedStatuses) &
                         Builders<Fixture>.Filter.Regex(f => f.Round, new BsonRegularExpression(includeRegex, "i"));

            if (!string.IsNullOrWhiteSpace(excludeRegex))
            {
                filter &= Builders<Fixture>.Filter.Not(
                    Builders<Fixture>.Filter.Regex(f => f.Round, new BsonRegularExpression(excludeRegex, "i")));
            }

            return await _collection.Find(filter).SortByDescending(f => f.Date).Limit(1).FirstOrDefaultAsync();
        }

        public Task UpsertAsync(Fixture fixture) => base.UpsertAsync(fixture.Id, fixture);
        Task<Fixture> IFixtureRepository.GetByIdAsync(int id) => base.GetByIdAsync(id);
        Task<IEnumerable<Fixture>> IFixtureRepository.GetAllAsync() => base.GetAllAsync();

        public async Task<IEnumerable<Fixture>> GetRecentByTeamIdAsync(int teamId, int limit = 10, int? season = null, int? leagueId = null)
        {
            var filters = new List<FilterDefinition<Fixture>>
            {
                Builders<Fixture>.Filter.Or(
                    Builders<Fixture>.Filter.Eq(f => f.HomeTeamId, teamId),
                    Builders<Fixture>.Filter.Eq(f => f.AwayTeamId, teamId)
                )
            };

            if (season.HasValue)
            {
                filters.Add(Builders<Fixture>.Filter.Eq(f => f.Season, season.Value));
            }

            if (leagueId.HasValue)
            {
                filters.Add(Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId.Value));
            }

            var filter = Builders<Fixture>.Filter.And(filters);
            return await _collection.Find(filter).SortByDescending(f => f.Date).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<Fixture>> GetH2HByTeamsAsync(int teamId1, int teamId2, int limit = 20, bool onlyFinished = true)
        {
            var forward = Builders<Fixture>.Filter.Eq(f => f.HomeTeamId, teamId1) &
                          Builders<Fixture>.Filter.Eq(f => f.AwayTeamId, teamId2);
            var reverse = Builders<Fixture>.Filter.Eq(f => f.HomeTeamId, teamId2) &
                          Builders<Fixture>.Filter.Eq(f => f.AwayTeamId, teamId1);

            var filter = Builders<Fixture>.Filter.Or(forward, reverse);
            if (onlyFinished)
            {
                filter &= Builders<Fixture>.Filter.In(f => f.Status, FinishedStatuses);
            }

            var safeLimit = limit <= 0 ? 20 : Math.Min(limit, 200);
            return await _collection.Find(filter).SortByDescending(f => f.Date).Limit(safeLimit).ToListAsync();
        }

        public async Task<IEnumerable<int>> GetTeamIdsByLeaguesAndSeasonsAsync(IEnumerable<int> leagueIds, int startYear, int endYear)
        {
            var ids = leagueIds?.Where(x => x > 0).Distinct().ToList() ?? new List<int>();
            if (ids.Count == 0) return Array.Empty<int>();

            var filter = Builders<Fixture>.Filter.And(
                Builders<Fixture>.Filter.In(f => f.LeagueId, ids),
                Builders<Fixture>.Filter.Gte(f => f.Season, startYear),
                Builders<Fixture>.Filter.Lte(f => f.Season, endYear)
            );

            var docs = await _collection.Aggregate()
                .Match(filter)
                .Project(new BsonDocument
                {
                    { "ids", new BsonArray { "$HomeTeamId", "$AwayTeamId" } }
                })
                .Unwind("ids")
                .Group(new BsonDocument
                {
                    { "_id", BsonNull.Value },
                    { "ids", new BsonDocument("$addToSet", "$ids") }
                })
                .ToListAsync();

            var arr = docs.FirstOrDefault()?["ids"].AsBsonArray;
            if (arr == null) return Array.Empty<int>();
            return arr.Select(x => x.AsInt32).Where(x => x > 0).ToList();
        }

        public async Task<IEnumerable<int>> GetTeamIdsByLeagueAsync(int leagueId, int? season)
        {
            if (leagueId <= 0) return Array.Empty<int>();

            var filter = Builders<Fixture>.Filter.Eq(f => f.LeagueId, leagueId);
            if (season.HasValue)
            {
                filter = Builders<Fixture>.Filter.And(filter, Builders<Fixture>.Filter.Eq(f => f.Season, season.Value));
            }

            var docs = await _collection.Aggregate()
                .Match(filter)
                .Project(new BsonDocument
                {
                    { "ids", new BsonArray { "$HomeTeamId", "$AwayTeamId" } }
                })
                .Unwind("ids")
                .Group(new BsonDocument
                {
                    { "_id", BsonNull.Value },
                    { "ids", new BsonDocument("$addToSet", "$ids") }
                })
                .ToListAsync();

            var arr = docs.FirstOrDefault()?["ids"].AsBsonArray;
            if (arr == null) return Array.Empty<int>();
            return arr.Select(x => x.AsInt32).Where(x => x > 0).ToList();
        }

        public async Task<IEnumerable<int>> GetDistinctLeagueIdsAsync()
        {
            var filter = Builders<Fixture>.Filter.Empty;
            return await _collection.Distinct(f => f.LeagueId, filter).ToListAsync();
        }

        public async Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds)
        {
            var ids = leagueIds.ToList();
            if (ids.Count == 0) return new Dictionary<int, IEnumerable<int>>();

            var filter = Builders<Fixture>.Filter.In(f => f.LeagueId, ids);

            var docs = await _collection.Aggregate()
                .Match(filter)
                .Group(new BsonDocument
                {
                    { "_id", "$LeagueId" },
                    { "seasons", new BsonDocument("$addToSet", "$Season") }
                })
                .ToListAsync();

            var result = new Dictionary<int, IEnumerable<int>>();
            foreach (var doc in docs)
            {
                if (!doc.Contains("_id") || doc["_id"].IsBsonNull) continue;
                var leagueId = doc["_id"].AsInt32;
                var seasons = doc.Contains("seasons") ? doc["seasons"].AsBsonArray.Select(x => x.AsInt32).Distinct().ToList() : new List<int>();
                result[leagueId] = seasons;
            }
            return result;
        }
    }

    public class MatchDetailsRepository : MongoRepository<MatchDetails>, IMatchDetailsRepository
    {
        public MatchDetailsRepository(IMongoDatabase database) : base(database, "match_details") { }

        public Task UpsertAsync(MatchDetails details) => base.UpsertAsync(details.FixtureId, details);
        public async Task<MatchDetails> GetByFixtureIdAsync(int fixtureId) => await base.GetByIdAsync(fixtureId);
        public async Task<IEnumerable<MatchDetails>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds)
        {
            var ids = fixtureIds?.Distinct().ToList() ?? new List<int>();
            if (ids.Count == 0) return new List<MatchDetails>();

            var filter = Builders<MatchDetails>.Filter.In("_id", ids);
            return await _collection.Find(filter).ToListAsync();
        }
    }

    public class StandingRepository : MongoRepository<Standing>, IStandingRepository
    {
        public StandingRepository(IMongoDatabase database) : base(database, "standings") { }

        public Task UpsertAsync(Standing standing) => base.UpsertAsync(standing.Id, standing);
        public async Task<Standing> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            return await _collection.Find(s => s.LeagueId == leagueId && s.Season == season).FirstOrDefaultAsync();
        }

        public async Task<IEnumerable<int>> GetDistinctLeagueIdsAsync()
        {
            var filter = Builders<Standing>.Filter.Empty;
            return await _collection.Distinct(s => s.LeagueId, filter).ToListAsync();
        }

        public async Task<IEnumerable<int>> GetDistinctSeasonsByLeagueIdAsync(int leagueId)
        {
            var filter = Builders<Standing>.Filter.Eq(s => s.LeagueId, leagueId);
            return await _collection.Distinct(s => s.Season, filter).ToListAsync();
        }

        public async Task<IEnumerable<Standing>> GetByTeamIdAsync(int teamId)
        {
            var filter = Builders<Standing>.Filter.ElemMatch(s => s.Rankings, r => r.TeamId == teamId);
            return await _collection.Find(filter).SortByDescending(s => s.Season).ToListAsync();
        }

        public async Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds)
        {
            var ids = leagueIds.ToList();
            if (ids.Count == 0) return new Dictionary<int, IEnumerable<int>>();

            var filter = Builders<Standing>.Filter.In(s => s.LeagueId, ids);

            var docs = await _collection.Aggregate()
                .Match(filter)
                .Group(new BsonDocument
                {
                    { "_id", "$LeagueId" },
                    { "seasons", new BsonDocument("$addToSet", "$Season") }
                })
                .ToListAsync();

            var result = new Dictionary<int, IEnumerable<int>>();
            foreach (var doc in docs)
            {
                if (!doc.Contains("_id") || doc["_id"].IsBsonNull) continue;
                var leagueId = doc["_id"].AsInt32;
                var seasons = doc.Contains("seasons") ? doc["seasons"].AsBsonArray.Select(x => x.AsInt32).Distinct().ToList() : new List<int>();
                result[leagueId] = seasons;
            }
            return result;
        }
    }

    public class MatchPredictionRepository : MongoRepository<MatchPrediction>, IMatchPredictionRepository
    {
        public MatchPredictionRepository(IMongoDatabase database) : base(database, "match_predictions") { }

        public Task UpsertAsync(MatchPrediction prediction) => base.UpsertAsync(prediction.FixtureId, prediction);
        public async Task<MatchPrediction> GetByFixtureIdAsync(int fixtureId) => await base.GetByIdAsync(fixtureId);

        public async Task<IEnumerable<MatchPrediction>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds)
        {
            var ids = fixtureIds.ToList();
            if (ids.Count == 0) return Array.Empty<MatchPrediction>();
            var filter = Builders<MatchPrediction>.Filter.In(p => p.FixtureId, ids);
            return await _collection.Find(filter).ToListAsync();
        }
    }

    public class MatchOddsRepository : MongoRepository<MatchOdds>, IMatchOddsRepository
    {
        public MatchOddsRepository(IMongoDatabase database) : base(database, "match_odds") { }

        public Task UpsertAsync(MatchOdds odds) => base.UpsertAsync(odds.FixtureId, odds);
        public async Task<MatchOdds> GetByFixtureIdAsync(int fixtureId) => await base.GetByIdAsync(fixtureId);

        public async Task<IEnumerable<MatchOdds>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds)
        {
            var ids = fixtureIds.ToList();
            if (ids.Count == 0) return Array.Empty<MatchOdds>();
            var filter = Builders<MatchOdds>.Filter.In(o => o.FixtureId, ids);
            return await _collection.Find(filter).ToListAsync();
        }
    }

    public class MatchH2HRepository : MongoRepository<MatchH2H>, IMatchH2HRepository
    {
        public MatchH2HRepository(IMongoDatabase database) : base(database, "match_h2h") { }

        public Task UpsertAsync(MatchH2H h2h) => base.UpsertAsync(h2h.Id, h2h);
        public async Task<MatchH2H> GetByIdAsync(string id) => await base.GetByIdAsync(id);
    }

    public class TopScorerRepository : MongoRepository<TopScorer>, ITopScorerRepository
    {
        public TopScorerRepository(IMongoDatabase database) : base(database, "top_scorers") { }

        public Task UpsertAsync(TopScorer topScorer) => base.UpsertAsync(topScorer.Id, topScorer);
        public async Task<TopScorer> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            return await _collection.Find(ts => ts.LeagueId == leagueId && ts.Season == season).FirstOrDefaultAsync();
        }
    }

    public class CoachRepository : MongoRepository<Coach>, ICoachRepository
    {
        public CoachRepository(IMongoDatabase database) : base(database, "coaches") { }

        public Task UpsertAsync(Coach coach) => base.UpsertAsync(coach.Id, coach);
        public async Task<Coach> GetByIdAsync(int id) => await base.GetByIdAsync(id);
        public new async Task<IEnumerable<Coach>> GetAllAsync() => await base.GetAllAsync();

        public async Task<IEnumerable<Coach>> GetByTeamIdAsync(int teamId)
        {
            var filter = Builders<Coach>.Filter.Eq(c => c.TeamId, teamId);
            return await _collection.Find(filter).ToListAsync();
        }
    }

    public sealed class WorldCupDigestItemRepository : MongoRepository<WorldCupDigestItem>, IWorldCupDigestItemRepository
    {
        public WorldCupDigestItemRepository(IMongoDatabase database) : base(database, "worldcup_digest_items") { }

        public Task UpsertAsync(WorldCupDigestItem item) => base.UpsertAsync(item.Id, item);
        public async Task<WorldCupDigestItem?> GetByIdAsync(string id) => await base.GetByIdAsync(id);

        public async Task<IEnumerable<WorldCupDigestItem>> GetLatestAsync(int leagueId, int season, int limit, DateTime? before = null)
        {
            var filter = Builders<WorldCupDigestItem>.Filter.Eq(x => x.LeagueId, leagueId) &
                         Builders<WorldCupDigestItem>.Filter.Eq(x => x.Season, season);

            if (before.HasValue)
            {
                filter &= Builders<WorldCupDigestItem>.Filter.Lt(x => x.EventTime, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.EventTime).Limit(limit).ToListAsync();
        }

        public async Task<long> DeleteOlderThanAsync(int leagueId, int season, DateTime cutoffUtc)
        {
            var filter = Builders<WorldCupDigestItem>.Filter.Eq(x => x.LeagueId, leagueId) &
                         Builders<WorldCupDigestItem>.Filter.Eq(x => x.Season, season) &
                         Builders<WorldCupDigestItem>.Filter.Lt(x => x.EventTime, cutoffUtc);

            var result = await _collection.DeleteManyAsync(filter);
            return result.DeletedCount;
        }
    }

    public sealed class NewsArticleRepository : MongoRepository<NewsArticle>, INewsArticleRepository
    {
        public NewsArticleRepository(IMongoDatabase database) : base(database, "news_articles") { }

        public async Task<NewsArticle?> GetByIdAsync(string id) => await base.GetByIdAsync(id);

        private static FilterDefinition<NewsArticle> BuildVisibleStatusFilter()
        {
            // The UI can show "new" articles (detail not crawled yet) so a language is never left empty.
            var done = Builders<NewsArticle>.Filter.Eq(x => x.Status, "done");
            var @new = Builders<NewsArticle>.Filter.Eq(x => x.Status, "new");
            var missing = Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.Status), false);
            return done | @new | missing;
        }

        private static FilterDefinition<NewsArticle> BuildLanguageFilter(string language)
        {
            // Backward compatibility: legacy (CN-only) data may lack the Language field.
            var langFilter = Builders<NewsArticle>.Filter.Eq(x => x.Language, language);
            if (string.Equals(language, "zh", StringComparison.OrdinalIgnoreCase))
            {
                var missing = Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.Language), false);
                var empty = Builders<NewsArticle>.Filter.Eq(x => x.Language, string.Empty);
                langFilter = langFilter | missing | empty;
            }

            return langFilter;
        }

        private static FilterDefinition<NewsArticle> BuildStatusFilter(string status)
        {
            status = string.IsNullOrWhiteSpace(status) ? "done" : status.Trim().ToLowerInvariant();
            return Builders<NewsArticle>.Filter.Eq(x => x.Status, status);
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestDoneAsync(int limit, DateTime? before = null)
        {
            var filter = BuildVisibleStatusFilter();

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestDoneByTagAsync(string tag, int limit, DateTime? before = null)
        {
            var filter = Builders<NewsArticle>.Filter.AnyEq(x => x.Tags, tag) & BuildVisibleStatusFilter();

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAsync(string language, int limit, DateTime? before = null)
        {
            var filter = BuildVisibleStatusFilter() & BuildLanguageFilter(language);

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAndTagAsync(string language, string tag, int limit, DateTime? before = null)
        {
            var filter =
                BuildVisibleStatusFilter() &
                BuildLanguageFilter(language) &
                Builders<NewsArticle>.Filter.AnyEq(x => x.Tags, tag);

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestByLanguageAndStatusAsync(string language, string status, int limit, DateTime? before = null)
        {
            var filter = BuildStatusFilter(status) & BuildLanguageFilter(language);

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<NewsArticle>> GetLatestByLanguageTagAndStatusAsync(string language, string tag, string status, int limit, DateTime? before = null)
        {
            var filter =
                BuildStatusFilter(status) &
                BuildLanguageFilter(language) &
                Builders<NewsArticle>.Filter.AnyEq(x => x.Tags, tag);

            if (before.HasValue)
            {
                filter &= Builders<NewsArticle>.Filter.Lt(x => x.PublishedAt, before.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.PublishedAt).Limit(limit).ToListAsync();
        }

        public async Task<IEnumerable<string>> GetTopTagsDoneAsync(int limit, IEnumerable<string> exclude)
        {
            var excludeList = new HashSet<string>(exclude ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            var tags = await _collection
                .AsQueryable()
                .Where(x => x.Status == "done" || x.Status == "new")
                .SelectMany(x => x.Tags)
                .Where(t => !excludeList.Contains(t))
                .GroupBy(t => t)
                .Select(g => new { Tag = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Tag)
                .Take(limit)
                .ToListAsync();

            return tags.Select(x => x.Tag).ToList();
        }

        public async Task<IEnumerable<string>> GetTopTagsDoneByLanguageAsync(string language, int limit, IEnumerable<string> exclude)
        {
            var excludeList = new HashSet<string>(exclude ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            var tags = await _collection
                .AsQueryable()
                .Where(x => x.Status == "done" || x.Status == "new")
                .Where(x => language == "zh"
                    ? (x.Language == language || x.Language == null || x.Language == string.Empty)
                    : x.Language == language)
                .SelectMany(x => x.Tags)
                .Where(t => !excludeList.Contains(t))
                .GroupBy(t => t)
                .Select(g => new { Tag = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Tag)
                .Take(limit)
                .ToListAsync();

            return tags.Select(x => x.Tag).ToList();
        }

        public async Task<IEnumerable<NewsArticle>> GetNewForDetailAsync(int limit, int maxAttemptCount)
        {
            limit = Math.Clamp(limit, 1, 100);
            maxAttemptCount = Math.Clamp(maxAttemptCount, 1, 50);

            var statusNewOrMissing =
                Builders<NewsArticle>.Filter.Eq(x => x.Status, "new") |
                Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.Status), false);

            var attemptUnderLimitOrMissing =
                Builders<NewsArticle>.Filter.Lt(x => x.DetailAttemptCount, maxAttemptCount) |
                Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.DetailAttemptCount), false);

            var filter = statusNewOrMissing & attemptUnderLimitOrMissing;

            // Sort by PublishedAt DESC first (fresh content), but also consider CreatedAt DESC
            // so newly ingested articles with old PublishedAt (e.g. stale RSS feeds) don't starve forever.
            var sort = Builders<NewsArticle>.Sort.Descending(x => x.PublishedAt).Descending(x => x.CreatedAt);
            return await _collection.Find(filter).Sort(sort).Limit(limit).ToListAsync();
        }

        public async Task UpsertOverviewAsync(NewsArticle article)
        {
            var now = DateTime.UtcNow;
            static string NormalizeUrlOrEmpty(string? value)
            {
                return (value ?? string.Empty).Trim().Trim('`', '"', '\'');
            }

            var lang = (article.Language ?? string.Empty).Trim();
            var urlNorm = NormalizeUrlOrEmpty(article.UrlNormalized);
            if (string.IsNullOrWhiteSpace(urlNorm))
            {
                // fallback: if the caller did not set UrlNormalized, use Url (already normalised by NormalizeUrl in the parser).
                urlNorm = NormalizeUrlOrEmpty(article.Url);
            }

            var update = Builders<NewsArticle>.Update
                .Set(x => x.Language, lang)
                .Set(x => x.SourceName, article.SourceName)
                .Set(x => x.SourceUrl, (article.SourceUrl ?? string.Empty).Trim().Trim('`', '"', '\''))
                .Set(x => x.Url, (article.Url ?? string.Empty).Trim().Trim('`', '"', '\''))
                .Set(x => x.UrlNormalized, urlNorm)
                .Set(x => x.Title, article.Title)
                .Set(x => x.Excerpt, article.Excerpt)
                .Set(x => x.PublishedAt, article.PublishedAt)
                .Set(x => x.UpdatedAt, now)
                .Set(x => x.Tags, article.Tags)
                .SetOnInsert(x => x.CreatedAt, now)
                .SetOnInsert(x => x.Id, article.Id)
                .SetOnInsert(x => x.Status, "new")
                .SetOnInsert(x => x.ContentText, string.Empty)
                .SetOnInsert(x => x.ContentImages, new List<string>())
                .SetOnInsert(x => x.DetailAttemptCount, 0);

            if (!string.IsNullOrWhiteSpace(article.ImageUrl))
            {
                update = update.Set(x => x.ImageUrl, article.ImageUrl.Trim().Trim('`', '"', '\''));
            }

            var filter = Builders<NewsArticle>.Filter.Eq(x => x.Language, lang) &
                         Builders<NewsArticle>.Filter.Eq(x => x.UrlNormalized, urlNorm);

            await _collection.UpdateOneAsync(
                filter,
                update,
                new UpdateOptions { IsUpsert = true });

            var missingFilter =
                filter &
                Builders<NewsArticle>.Filter.Exists(nameof(NewsArticle.Status), false);

            var missingUpdate = Builders<NewsArticle>.Update
                .Set(x => x.Status, "new")
                .Set(x => x.ContentText, string.Empty)
                .Set(x => x.ContentImages, new List<string>())
                .Set(x => x.DetailAttemptCount, 0)
                .Set(x => x.DetailLastError, string.Empty);

            await _collection.UpdateOneAsync(missingFilter, missingUpdate);
        }

        public async Task MarkDoneAsync(string id, string contentText, IEnumerable<string> contentImages, IEnumerable<NewsContentBlock> contentBlocks, string? imageUrl, DateTime fetchedAtUtc)
        {
            static string NormalizeUrlOrEmpty(string? value)
            {
                return (value ?? string.Empty).Trim().Trim('`', '"', '\'');
            }

            var normalizedImages = (contentImages ?? Array.Empty<string>())
                .Select(NormalizeUrlOrEmpty)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var normalizedBlocks = (contentBlocks ?? Array.Empty<NewsContentBlock>())
                .Select(b => new NewsContentBlock
                {
                    Type = (b.Type ?? "p").Trim(),
                    Text = (b.Text ?? string.Empty).Trim(),
                    Url = NormalizeUrlOrEmpty(b.Url),
                    Caption = (b.Caption ?? string.Empty).Trim()
                })
                .Where(b =>
                    !string.IsNullOrWhiteSpace(b.Type) &&
                    (b.Type.Equals("img", StringComparison.OrdinalIgnoreCase) ||
                     b.Type.Equals("iframe", StringComparison.OrdinalIgnoreCase) ||
                     b.Type.Equals("video", StringComparison.OrdinalIgnoreCase)
                        ? !string.IsNullOrWhiteSpace(b.Url)
                        : !string.IsNullOrWhiteSpace(b.Text)))
                .ToList();

            var update = Builders<NewsArticle>.Update
                .Set(x => x.Status, "done")
                .Set(x => x.ContentText, contentText)
                .Set(x => x.ContentImages, normalizedImages)
                .Set(x => x.ContentBlocks, normalizedBlocks)
                .Set(x => x.DetailFetchedAt, fetchedAtUtc)
                .Set(x => x.DetailLastError, string.Empty)
                .Set(x => x.DetailFailedAt, null)
                .Set(x => x.UpdatedAt, fetchedAtUtc);

            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                update = update.Set(x => x.ImageUrl, imageUrl);
            }

            await _collection.UpdateOneAsync(
                Builders<NewsArticle>.Filter.Eq(x => x.Id, id),
                update);
        }

        public async Task IncrementDetailAttemptAsync(string id, string reason, DateTime updatedAtUtc)
        {
            reason ??= string.Empty;
            if (reason.Length > 800) reason = reason.Substring(0, 800);

            var update = Builders<NewsArticle>.Update
                .Inc(x => x.DetailAttemptCount, 1)
                .Set(x => x.DetailLastError, reason)
                .Set(x => x.UpdatedAt, updatedAtUtc);

            await _collection.UpdateOneAsync(
                Builders<NewsArticle>.Filter.Eq(x => x.Id, id),
                update);
        }

        public async Task MarkDetailFailedAsync(string id, string reason, DateTime failedAtUtc)
        {
            reason ??= string.Empty;
            if (reason.Length > 800) reason = reason.Substring(0, 800);

            var update = Builders<NewsArticle>.Update
                .Set(x => x.Status, "fail")
                .Set(x => x.DetailLastError, reason)
                .Set(x => x.DetailFailedAt, failedAtUtc)
                .Set(x => x.UpdatedAt, failedAtUtc);

            await _collection.UpdateOneAsync(
                Builders<NewsArticle>.Filter.Eq(x => x.Id, id),
                update);
        }
    }

    public class LiveRoomRepository : MongoRepository<LiveRoom>, ILiveRoomRepository
    {
        public LiveRoomRepository(IMongoDatabase database) : base(database, "live_rooms") { }

        public Task UpsertAsync(LiveRoom liveRoom) => base.UpsertAsync(liveRoom.Id, liveRoom);
        public async Task<LiveRoom> GetByIdAsync(string id) => await base.GetByIdAsync(id);
        public new async Task<IEnumerable<LiveRoom>> GetAllAsync() => await base.GetAllAsync();
    }

    public class ViewerUserRepository : MongoRepository<ViewerUser>, IViewerUserRepository
    {
        public ViewerUserRepository(IMongoDatabase database) : base(database, "viewer_users") { }

        public async Task<ViewerUser?> GetByIdAsync(string id)
        {
            return await _collection.Find(Builders<ViewerUser>.Filter.Eq(x => x.Id, id)).FirstOrDefaultAsync();
        }

        public async Task<ViewerUser?> GetByNormalizedUsernameAsync(string normalizedUsername)
        {
            return await _collection.Find(Builders<ViewerUser>.Filter.Eq(x => x.NormalizedUsername, normalizedUsername)).FirstOrDefaultAsync();
        }

        public Task CreateAsync(ViewerUser user)
        {
            return _collection.InsertOneAsync(user);
        }

        public async Task<IEnumerable<ViewerUser>> GetInactiveEligibleForActivationAsync(DateTime cutoffUtc, int limit)
        {
            var safeLimit = limit <= 0 ? 200 : Math.Min(limit, 2000);
            var filter = Builders<ViewerUser>.Filter.And(
                Builders<ViewerUser>.Filter.Eq(x => x.IsActive, false),
                Builders<ViewerUser>.Filter.Lte(x => x.CreatedAtUtc, cutoffUtc));

            return await _collection.Find(filter).SortBy(x => x.CreatedAtUtc).Limit(safeLimit).ToListAsync();
        }

        public Task SetActiveAsync(IEnumerable<string> userIds, DateTime activatedAtUtc)
        {
            var ids = userIds?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList() ?? new List<string>();
            if (ids.Count == 0) return Task.CompletedTask;

            var filter = Builders<ViewerUser>.Filter.And(
                Builders<ViewerUser>.Filter.In(x => x.Id, ids),
                Builders<ViewerUser>.Filter.Eq(x => x.IsActive, false));

            var update = Builders<ViewerUser>.Update
                .Set(x => x.IsActive, true)
                .Set(x => x.ActivatedAtUtc, activatedAtUtc);

            return _collection.UpdateManyAsync(filter, update);
        }
    }

    public class LiveRoomCommentRepository : MongoRepository<LiveRoomComment>, ILiveRoomCommentRepository
    {
        public LiveRoomCommentRepository(IMongoDatabase database) : base(database, "live_room_comments") { }

        public Task InsertAsync(LiveRoomComment comment)
        {
            return _collection.InsertOneAsync(comment);
        }

        public async Task<IEnumerable<LiveRoomComment>> GetLatestByRoomAsync(string roomId, int limit, DateTime? beforeUtc = null)
        {
            var safeLimit = limit <= 0 ? 50 : Math.Min(limit, 200);
            var filter = Builders<LiveRoomComment>.Filter.Eq(x => x.RoomId, roomId);
            if (beforeUtc.HasValue)
            {
                filter &= Builders<LiveRoomComment>.Filter.Lt(x => x.CreatedAtUtc, beforeUtc.Value);
            }

            return await _collection.Find(filter).SortByDescending(x => x.CreatedAtUtc).Limit(safeLimit).ToListAsync();
        }
    }

    public class AppSettingRepository : MongoRepository<AppSetting>, IAppSettingRepository
    {
        public AppSettingRepository(IMongoDatabase database) : base(database, "app_settings") { }

        public async Task<int?> GetIntAsync(string key)
        {
            var setting = await _collection.Find(Builders<AppSetting>.Filter.Eq(x => x.Id, key)).FirstOrDefaultAsync();
            return setting?.IntValue;
        }

        public Task SetIntAsync(string key, int value, DateTime updatedAtUtc)
        {
            var setting = new AppSetting
            {
                Id = key,
                IntValue = value,
                UpdatedAtUtc = updatedAtUtc
            };

            return base.UpsertAsync(setting.Id, setting);
        }
    }

    public sealed class WorkerErrorLogRepository : MongoRepository<WorkerErrorLog>, IWorkerErrorLogRepository
    {
        public WorkerErrorLogRepository(IMongoDatabase database) : base(database, "worker_error_logs") { }

        public Task InsertAsync(WorkerErrorLog log) => _collection.InsertOneAsync(log);
    }

    public sealed class LeagueSeasonRepository : MongoRepository<LeagueSeason>, ILeagueSeasonRepository
    {
        public LeagueSeasonRepository(IMongoDatabase database) : base(database, "league_seasons") { }

        public async Task<LeagueSeason?> GetNextNotYetAsync()
        {
            var filter = Builders<LeagueSeason>.Filter.Eq(x => x.Status, "not_yet");
            return await _collection.Find(filter)
                .SortBy(x => x.Tier)
                .ThenBy(x => x.LeagueId)
                .ThenBy(x => x.Season)
                .FirstOrDefaultAsync();
        }

        Task<IEnumerable<LeagueSeason>> ILeagueSeasonRepository.GetAllAsync() => base.GetAllAsync();

        public Task UpsertAsync(LeagueSeason entry) => base.UpsertAsync(entry.Id, entry);

        public async Task<long> CountByStatusAsync(string status)
        {
            var filter = Builders<LeagueSeason>.Filter.Eq(x => x.Status, status);
            return await _collection.CountDocumentsAsync(filter);
        }

        public async Task<long> DeleteNotYetAsync()
        {
            var filter = Builders<LeagueSeason>.Filter.Eq(x => x.Status, "not_yet");
            var result = await _collection.DeleteManyAsync(filter);
            return result.DeletedCount;
        }

        public async Task<HashSet<int>> GetReadyLeagueIdsAsync()
        {
            var filter = Builders<LeagueSeason>.Filter.Eq(x => x.Status, "done");
            var doneEntries = await _collection.Find(filter).ToListAsync();
            return doneEntries.Select(x => x.LeagueId).ToHashSet();
        }
    }
}
