using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using MainApp.Application.Services;
using MainApp.Domain.Entities;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Extensions.Options;
using Moq;

namespace MainApp.Tests;

[TestClass]
public sealed class WorldCupServiceTests
{
    private sealed class OptionsSnapshotFake<T> : IOptionsSnapshot<T> where T : class, new()
    {
        public OptionsSnapshotFake(T value) { Value = value; }
        public T Value { get; }
        public T Get(string? name) => Value;
    }

    [TestMethod]
    public async Task GetOverviewAsync_AppliesRoundFilter_Limits_Sorts_AndMapsTeams()
    {
        var leagueId = 999;
        var season = 2026;

        var fixtures = new List<Fixture>
        {
            new()
            {
                Id = 1,
                LeagueId = leagueId,
                Season = season,
                Round = "Final",
                Date = new DateTime(2026, 6, 10, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 10,
                AwayTeamId = 20
            },
            new()
            {
                Id = 2,
                LeagueId = leagueId,
                Season = season,
                Round = "Final",
                Date = new DateTime(2026, 6, 11, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 10,
                AwayTeamId = 30
            },
            new()
            {
                Id = 3,
                LeagueId = leagueId,
                Season = season,
                Round = "Semi Final",
                Date = new DateTime(2026, 6, 9, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 10,
                AwayTeamId = 40
            },
            new()
            {
                Id = 4,
                LeagueId = 123,
                Season = season,
                Round = "Final",
                Date = new DateTime(2026, 6, 8, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 10,
                AwayTeamId = 20
            }
        };

        var fixtureRepo = new FixtureRepositoryFake(fixtures);
        var standingRepo = new StandingRepositoryFake();
        var topScorerRepo = new TopScorerRepositoryFake();
        var digestRepo = new DigestRepositoryFake();
        var newsRepo = new NewsArticleRepositoryFake();
        var syncRepo = new SyncTrackingRepositoryFake();

        var teams = new[]
        {
            new Team { Id = 10, Name = "Home" },
            new Team { Id = 20, Name = "Away A" },
            new Team { Id = 30, Name = "Away B" },
            new Team { Id = 40, Name = "Away C" }
        };
        var leagues = new[] { new League { Id = leagueId, Name = "World Cup", Logo = "logo" } };

        var teamRepo = new TeamRepositoryFake(teams);
        var leagueRepo = new LeagueRepositoryFake(leagues);
        var venueRepo = new VenueRepositoryFake(Array.Empty<Venue>());

        var options = new OptionsSnapshotFake<WorldCupOptions>(new WorldCupOptions
        {
            LeagueId = leagueId,
            Season = season,
            Timezone = "UTC"
        });

        var service = new WorldCupService(
            options,
            new Mock<IRedisCacheService>().Object,
            fixtureRepo,
            standingRepo,
            topScorerRepo,
            digestRepo,
            new NewsService(new OptionsSnapshotFake<NewsOptions>(new NewsOptions()), new Mock<IRedisCacheService>().Object, newsRepo),
            syncRepo,
            teamRepo,
            leagueRepo,
            venueRepo);

        var dto = await service.GetOverviewAsync(
            leagueId: leagueId,
            season: season,
            startDate: new DateTime(2026, 6, 8),
            endDate: new DateTime(2026, 6, 12),
            fixturesLimit: 1,
            round: "final");

        Assert.AreEqual(1, dto.Fixtures.Count);
        Assert.AreEqual(3, dto.Fixtures[0].Id);
        Assert.AreEqual("Home", dto.Fixtures[0].HomeTeamName);
        Assert.AreEqual("Away C", dto.Fixtures[0].AwayTeamName);
        Assert.AreEqual("World Cup", dto.Fixtures[0].LeagueName);
    }

    [TestMethod]
    public async Task GetOverviewAsync_SwapsStartEnd_WhenInputIsReversed()
    {
        var leagueId = 999;
        var season = 2026;

        var fixtureRepo = new FixtureRepositoryFake(Array.Empty<Fixture>());
        var service = new WorldCupService(
            new OptionsSnapshotFake<WorldCupOptions>(new WorldCupOptions { LeagueId = leagueId, Season = season }),
            new Mock<IRedisCacheService>().Object,
            fixtureRepo,
            new StandingRepositoryFake(),
            new TopScorerRepositoryFake(),
            new DigestRepositoryFake(),
            new NewsService(new OptionsSnapshotFake<NewsOptions>(new NewsOptions()), new Mock<IRedisCacheService>().Object, new NewsArticleRepositoryFake()),
            new SyncTrackingRepositoryFake(),
            new TeamRepositoryFake(Array.Empty<Team>()),
            new LeagueRepositoryFake(Array.Empty<League>()),
            new VenueRepositoryFake(Array.Empty<Venue>()));

        await service.GetOverviewAsync(
            leagueId: leagueId,
            season: season,
            startDate: new DateTime(2026, 6, 20),
            endDate: new DateTime(2026, 6, 10));

        Assert.IsNotNull(fixtureRepo.LastStartUtc);
        Assert.IsNotNull(fixtureRepo.LastEndUtc);
        Assert.IsTrue(fixtureRepo.LastStartUtc <= fixtureRepo.LastEndUtc);
    }

    [TestMethod]
    public async Task GetBracketAsync_MapsRoundOf32_ToR32()
    {
        var leagueId = 999;
        var season = 2026;

        var fixtures = new List<Fixture>
        {
            new()
            {
                Id = 1,
                LeagueId = leagueId,
                Season = season,
                Round = "Round of 32",
                Date = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 10,
                AwayTeamId = 20
            },
            new()
            {
                Id = 2,
                LeagueId = leagueId,
                Season = season,
                Round = "Round of 16",
                Date = new DateTime(2026, 6, 10, 12, 0, 0, DateTimeKind.Utc),
                HomeTeamId = 30,
                AwayTeamId = 40
            }
        };

        var fixtureRepo = new FixtureRepositoryFake(fixtures);
        var service = new WorldCupService(
            new OptionsSnapshotFake<WorldCupOptions>(new WorldCupOptions { LeagueId = leagueId, Season = season }),
            new Mock<IRedisCacheService>().Object,
            fixtureRepo,
            new StandingRepositoryFake(),
            new TopScorerRepositoryFake(),
            new DigestRepositoryFake(),
            new NewsService(new OptionsSnapshotFake<NewsOptions>(new NewsOptions()), new Mock<IRedisCacheService>().Object, new NewsArticleRepositoryFake()),
            new SyncTrackingRepositoryFake(),
            new TeamRepositoryFake(new[]
            {
                new Team { Id = 10, Name = "A" },
                new Team { Id = 20, Name = "B" },
                new Team { Id = 30, Name = "C" },
                new Team { Id = 40, Name = "D" }
            }),
            new LeagueRepositoryFake(new[] { new League { Id = leagueId, Name = "World Cup" } }),
            new VenueRepositoryFake(Array.Empty<Venue>()));

        var dto = await service.GetBracketAsync(leagueId, season);

        Assert.IsTrue(dto.Rounds.ContainsKey("r32"));
        Assert.AreEqual(1, dto.Rounds["r32"].Count);
        Assert.AreEqual(1, dto.Rounds["r32"][0].Id);
        Assert.AreEqual(1, dto.Rounds["r16"].Count);
        Assert.AreEqual(2, dto.Rounds["r16"][0].Id);
    }

    [TestMethod]
    public async Task GetDigestAsync_ClampsLimit_AndReturnsNextCursor()
    {
        var digestRepo = new DigestRepositoryFake();
        digestRepo.SetResult(new[]
        {
            new WorldCupDigestItem { Id = "a", EventTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
            new WorldCupDigestItem { Id = "b", EventTime = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc) }
        });

        var service = new WorldCupService(
            new OptionsSnapshotFake<WorldCupOptions>(new WorldCupOptions { LeagueId = 1, Season = 2026 }),
            new Mock<IRedisCacheService>().Object,
            new FixtureRepositoryFake(Array.Empty<Fixture>()),
            new StandingRepositoryFake(),
            new TopScorerRepositoryFake(),
            digestRepo,
            new NewsService(new OptionsSnapshotFake<NewsOptions>(new NewsOptions()), new Mock<IRedisCacheService>().Object, new NewsArticleRepositoryFake()),
            new SyncTrackingRepositoryFake(),
            new TeamRepositoryFake(Array.Empty<Team>()),
            new LeagueRepositoryFake(Array.Empty<League>()),
            new VenueRepositoryFake(Array.Empty<Venue>()));

        var dto = await service.GetDigestAsync(limit: 1000);

        Assert.AreEqual(100, digestRepo.LastLimit);
        Assert.AreEqual(new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc), dto.NextCursor);
        Assert.AreEqual(2, dto.Items.Count);
    }

    [TestMethod]
    public async Task GetNewsAsync_PassesBefore_ClampsLimit_AndReturnsNextCursor()
    {
        var newsRepo = new NewsArticleRepositoryFake();
        newsRepo.SetResult(new[]
        {
            new NewsArticle { Id = "a", PublishedAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc) },
            new NewsArticle { Id = "b", PublishedAt = new DateTime(2026, 2, 1, 0, 2, 0, DateTimeKind.Utc) }
        });

        var service = new WorldCupService(
            new OptionsSnapshotFake<WorldCupOptions>(new WorldCupOptions { LeagueId = 1, Season = 2026 }),
            new Mock<IRedisCacheService>().Object,
            new FixtureRepositoryFake(Array.Empty<Fixture>()),
            new StandingRepositoryFake(),
            new TopScorerRepositoryFake(),
            new DigestRepositoryFake(),
            new NewsService(new OptionsSnapshotFake<NewsOptions>(new NewsOptions()), new Mock<IRedisCacheService>().Object, newsRepo),
            new SyncTrackingRepositoryFake(),
            new TeamRepositoryFake(Array.Empty<Team>()),
            new LeagueRepositoryFake(Array.Empty<League>()),
            new VenueRepositoryFake(Array.Empty<Venue>()));

        var before = new DateTime(2026, 2, 5, 0, 0, 0, DateTimeKind.Utc);
        var dto = await service.GetNewsAsync("en", limit: 0, before: before);

        Assert.AreEqual(1, newsRepo.LastLimit);
        Assert.AreEqual(before, newsRepo.LastBefore);
        Assert.AreEqual("worldcup", newsRepo.LastTag);
        Assert.AreEqual(new DateTime(2026, 2, 1, 0, 2, 0, DateTimeKind.Utc), dto.NextCursor);
    }

    private sealed class VenueRepositoryFake : IVenueRepository
    {
        private readonly List<Venue> _venues;

        public VenueRepositoryFake(IEnumerable<Venue> venues)
        {
            _venues = venues.ToList();
        }

        public Task<Venue> GetByIdAsync(int id) => Task.FromResult(_venues.FirstOrDefault(v => v.Id == id)!);
        public Task<IEnumerable<Venue>> GetByIdsAsync(IEnumerable<int> ids) => Task.FromResult<IEnumerable<Venue>>(_venues.Where(v => ids.Contains(v.Id)).ToList());
        public Task UpsertAsync(Venue venue) => Task.CompletedTask;
    }

    private sealed class FixtureRepositoryFake : IFixtureRepository
    {
        private readonly List<Fixture> _fixtures;

        public FixtureRepositoryFake(IEnumerable<Fixture> fixtures)
        {
            _fixtures = fixtures.ToList();
        }

        public DateTime? LastStartUtc { get; private set; }
        public DateTime? LastEndUtc { get; private set; }

        public Task<IEnumerable<Fixture>> GetByDateRangeAsync(DateTime start, DateTime end)
        {
            LastStartUtc = start;
            LastEndUtc = end;

            var items = _fixtures.Where(f => f.Date >= start && f.Date <= end);
            return Task.FromResult<IEnumerable<Fixture>>(items.ToList());
        }

        public Task<IEnumerable<Fixture>> GetByLeagueSeasonAndDateRangeAsync(int leagueId, int season, DateTime start, DateTime end)
        {
            LastStartUtc = start;
            LastEndUtc = end;

            var items = _fixtures.Where(f => f.LeagueId == leagueId && f.Season == season && f.Date >= start && f.Date <= end);
            return Task.FromResult<IEnumerable<Fixture>>(items.ToList());
        }

        public Task<IEnumerable<Fixture>> GetAllAsync() => throw new NotSupportedException();
        public Task<IEnumerable<Fixture>> GetByDateAsync(DateTime date) => throw new NotSupportedException();
        public Task<IEnumerable<Fixture>> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            var items = _fixtures.Where(f => f.LeagueId == leagueId && f.Season == season);
            return Task.FromResult<IEnumerable<Fixture>>(items.ToList());
        }
        public Task<long> CountFinishedByLeagueAndSeasonAsync(int leagueId, int season)
        {
            var finished = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "FT", "AET", "PEN" };
            var count = _fixtures.LongCount(f => f.LeagueId == leagueId && f.Season == season && finished.Contains(f.Status ?? string.Empty));
            return Task.FromResult(count);
        }

        public Task<DateTime?> GetEarliestFixtureDateUtcByLeagueAndSeasonAsync(int leagueId, int season)
        {
            var first = _fixtures
                .Where(f => f.LeagueId == leagueId && f.Season == season)
                .OrderBy(f => f.Date)
                .Select(f => (DateTime?)f.Date)
                .FirstOrDefault();
            return Task.FromResult(first);
        }
        public Task<IEnumerable<Fixture>> GetByDateFilteredAsync(DateTime date, int? leagueId, int? teamId) => throw new NotSupportedException();
        public Task<IEnumerable<Fixture>> GetByDateRangeFilteredAsync(DateTime start, DateTime end, int? leagueId, int? teamId) => throw new NotSupportedException();
        public Task<Fixture?> GetLatestFinishedByRoundRegexAsync(int leagueId, int season, string includeRegex, string? excludeRegex = null) => Task.FromResult<Fixture?>(null);
        public Task<IEnumerable<Fixture>> GetH2HByTeamsAsync(int teamId1, int teamId2, int limit = 20, bool onlyFinished = true) => throw new NotSupportedException();
        public Task<IEnumerable<Fixture>> GetRecentByTeamIdAsync(int teamId, int limit = 10, int? season = null, int? leagueId = null) => throw new NotSupportedException();
        public Task<Fixture> GetByIdAsync(int id) => throw new NotSupportedException();
        public Task<IEnumerable<int>> GetTeamIdsByLeaguesAndSeasonsAsync(IEnumerable<int> leagueIds, int startYear, int endYear) => throw new NotSupportedException();
        public Task<IEnumerable<int>> GetTeamIdsByLeagueAsync(int leagueId, int? season) => throw new NotSupportedException();
        public Task<IEnumerable<int>> GetDistinctLeagueIdsAsync() => Task.FromResult<IEnumerable<int>>(_fixtures.Select(f => f.LeagueId).Distinct());
        public Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds)
        {
            var result = _fixtures.Where(f => leagueIds.Contains(f.LeagueId))
                .GroupBy(f => f.LeagueId)
                .ToDictionary(g => g.Key, g => (IEnumerable<int>)g.Select(f => f.Season).Distinct().ToList());
            return Task.FromResult<IDictionary<int, IEnumerable<int>>>(result);
        }
        public Task UpsertAsync(Fixture fixture) => throw new NotSupportedException();
    }

    private sealed class TeamRepositoryFake : ITeamRepository
    {
        private readonly Dictionary<int, Team> _teams;

        public TeamRepositoryFake(IEnumerable<Team> teams)
        {
            _teams = teams.ToDictionary(t => t.Id);
        }

        public Task<IEnumerable<Team>> GetByIdsAsync(IEnumerable<int> ids)
        {
            var result = ids.Distinct().Where(_teams.ContainsKey).Select(id => _teams[id]).ToList();
            return Task.FromResult<IEnumerable<Team>>(result);
        }

        public Task<Team> GetByIdAsync(int id) => Task.FromResult(_teams.TryGetValue(id, out var t) ? t : new Team { Id = id });
        public Task<IEnumerable<Team>> GetAllAsync() => Task.FromResult<IEnumerable<Team>>(_teams.Values.ToList());
        public Task UpsertAsync(Team team) => throw new NotSupportedException();
    }

    private sealed class LeagueRepositoryFake : ILeagueRepository
    {
        private readonly Dictionary<int, League> _leagues;

        public LeagueRepositoryFake(IEnumerable<League> leagues)
        {
            _leagues = leagues.ToDictionary(l => l.Id);
        }

        public Task<IEnumerable<League>> GetByIdsAsync(IEnumerable<int> ids)
        {
            var result = ids.Distinct().Where(_leagues.ContainsKey).Select(id => _leagues[id]).ToList();
            return Task.FromResult<IEnumerable<League>>(result);
        }

        public Task<League> GetByIdAsync(int id) => Task.FromResult(_leagues.TryGetValue(id, out var l) ? l : new League { Id = id });
        public Task<IEnumerable<League>> GetAllAsync() => Task.FromResult<IEnumerable<League>>(_leagues.Values.ToList());
        public Task UpsertAsync(League league) => throw new NotSupportedException();
    }

    private sealed class StandingRepositoryFake : IStandingRepository
    {
        public Task<Standing> GetByLeagueAndSeasonAsync(int leagueId, int season) => Task.FromResult<Standing>(null!);
        public Task<IEnumerable<int>> GetDistinctLeagueIdsAsync() => Task.FromResult<IEnumerable<int>>(Array.Empty<int>());
        public Task<IEnumerable<int>> GetDistinctSeasonsByLeagueIdAsync(int leagueId) => Task.FromResult<IEnumerable<int>>(Array.Empty<int>());
        public Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds) => Task.FromResult<IDictionary<int, IEnumerable<int>>>(new Dictionary<int, IEnumerable<int>>());
        public Task<IEnumerable<Standing>> GetByTeamIdAsync(int teamId) => Task.FromResult<IEnumerable<Standing>>(Array.Empty<Standing>());
        public Task UpsertAsync(Standing standing) => throw new NotSupportedException();
    }

    private sealed class TopScorerRepositoryFake : ITopScorerRepository
    {
        public Task<TopScorer> GetByLeagueAndSeasonAsync(int leagueId, int season) => Task.FromResult<TopScorer>(null!);
        public Task UpsertAsync(TopScorer topScorer) => throw new NotSupportedException();
    }

    private sealed class DigestRepositoryFake : IWorldCupDigestItemRepository
    {
        private List<WorldCupDigestItem> _result = new();

        public int? LastLimit { get; private set; }
        public DateTime? LastBefore { get; private set; }

        public void SetResult(IEnumerable<WorldCupDigestItem> items) => _result = items.ToList();

        public Task<IEnumerable<WorldCupDigestItem>> GetLatestAsync(int leagueId, int season, int limit, DateTime? before = null)
        {
            LastLimit = limit;
            LastBefore = before;
            return Task.FromResult<IEnumerable<WorldCupDigestItem>>(_result);
        }

        public Task<WorldCupDigestItem?> GetByIdAsync(string id) => Task.FromResult<WorldCupDigestItem?>(null);
        public Task<long> DeleteOlderThanAsync(int leagueId, int season, DateTime cutoffUtc) => Task.FromResult(0L);
        public Task UpsertAsync(WorldCupDigestItem item) => throw new NotSupportedException();
    }

    private sealed class NewsArticleRepositoryFake : INewsArticleRepository
    {
        private List<NewsArticle> _result = new();

        public int? LastLimit { get; private set; }
        public DateTime? LastBefore { get; private set; }
        public string? LastTag { get; private set; }
        public string? LastLanguage { get; private set; }

        public void SetResult(IEnumerable<NewsArticle> items) => _result = items.ToList();

        public Task<IEnumerable<NewsArticle>> GetLatestDoneAsync(int limit, DateTime? before = null)
        {
            LastLimit = limit;
            LastBefore = before;
            return Task.FromResult<IEnumerable<NewsArticle>>(_result);
        }

        public Task<IEnumerable<NewsArticle>> GetLatestDoneByTagAsync(string tag, int limit, DateTime? before = null)
        {
            LastTag = tag;
            return GetLatestDoneAsync(limit, before);
        }

        public Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAsync(string language, int limit, DateTime? before = null)
        {
            LastLanguage = language;
            return GetLatestDoneAsync(limit, before);
        }

        public Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAndTagAsync(string language, string tag, int limit, DateTime? before = null)
        {
            LastLanguage = language;
            LastTag = tag;
            return GetLatestDoneAsync(limit, before);
        }

        public Task<IEnumerable<NewsArticle>> GetLatestByLanguageAndStatusAsync(string language, string status, int limit, DateTime? before = null)
        {
            LastLanguage = language;
            return GetLatestDoneAsync(limit, before);
        }

        public Task<IEnumerable<NewsArticle>> GetLatestByLanguageTagAndStatusAsync(string language, string tag, string status, int limit, DateTime? before = null)
        {
            LastLanguage = language;
            LastTag = tag;
            return GetLatestDoneAsync(limit, before);
        }

        public Task<IEnumerable<string>> GetTopTagsDoneAsync(int limit, IEnumerable<string> exclude)
        {
            return Task.FromResult<IEnumerable<string>>(Array.Empty<string>());
        }

        public Task<IEnumerable<string>> GetTopTagsDoneByLanguageAsync(string language, int limit, IEnumerable<string> exclude)
        {
            LastLanguage = language;
            return Task.FromResult<IEnumerable<string>>(Array.Empty<string>());
        }

        public Task<IEnumerable<NewsArticle>> GetNewForDetailAsync(int limit, int maxAttemptCount)
        {
            return Task.FromResult<IEnumerable<NewsArticle>>(Array.Empty<NewsArticle>());
        }

        public Task<NewsArticle?> GetByIdAsync(string id) => Task.FromResult<NewsArticle?>(null);
        public Task UpsertOverviewAsync(NewsArticle article) => throw new NotSupportedException();
        public Task MarkDoneAsync(string id, string contentText, IEnumerable<string> contentImages, IEnumerable<NewsContentBlock> contentBlocks, string? imageUrl, DateTime fetchedAtUtc) => throw new NotSupportedException();
        public Task IncrementDetailAttemptAsync(string id, string reason, DateTime updatedAtUtc) => throw new NotSupportedException();
        public Task MarkDetailFailedAsync(string id, string reason, DateTime failedAtUtc) => throw new NotSupportedException();
    }

    private sealed class SyncTrackingRepositoryFake : ISyncTrackingRepository
    {
        public Task<SyncTracking?> GetAsync(string dataType, int leagueId, int season) => Task.FromResult<SyncTracking?>(null);
        public Task<IEnumerable<SyncTracking>> GetByTypeAsync(string dataType) => Task.FromResult<IEnumerable<SyncTracking>>(Array.Empty<SyncTracking>());
        public Task<IEnumerable<SyncTracking>> GetPendingByTypeAsync(string dataType) => Task.FromResult<IEnumerable<SyncTracking>>(Array.Empty<SyncTracking>());
        public Task UpsertAsync(SyncTracking tracking) => throw new NotSupportedException();
        public Task MarkStartedAsync(string dataType, int leagueId, int season) => throw new NotSupportedException();
        public Task MarkDoneAsync(string dataType, int leagueId, int season) => throw new NotSupportedException();
        public Task MarkFailedAsync(string dataType, int leagueId, int season, string error) => throw new NotSupportedException();
    }
}
