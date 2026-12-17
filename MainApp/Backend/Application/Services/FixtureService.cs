using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MainApp.Application.Services
{
    public class FixtureService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private static readonly HashSet<string> LiveStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Live", "LIVE", "1H", "2H", "HT", "ET", "BT", "P", "SUSP", "INT"
        };
        private static readonly TimeSpan MaxSaneLiveDuration = TimeSpan.FromHours(4);
        private const string LiveFixtureIdsCacheKey = "fixtures:live:ids";

        private readonly IFixtureRepository _fixtureRepository;
        private readonly IMatchDetailsRepository _matchDetailsRepository;
        private readonly IMatchPredictionRepository _predictionRepository;
        private readonly IMatchOddsRepository _oddsRepository;
        private readonly IMatchH2HRepository _h2hRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly ILeagueRepository _leagueRepository;
        private readonly IVenueRepository _venueRepository;
        private readonly IRedisCacheService _redisCache;
        private readonly IApiFootballClient _apiFootballClient;
        private readonly ILeagueSeasonRepository _leagueSeasonRepository;
        private readonly ILogger<FixtureService> _logger;

        public FixtureService(
            IFixtureRepository fixtureRepository, 
            IMatchDetailsRepository matchDetailsRepository,
            IMatchPredictionRepository predictionRepository,
            IMatchOddsRepository oddsRepository,
            IMatchH2HRepository h2hRepository,
            ITeamRepository teamRepository,
            ILeagueRepository leagueRepository,
            IVenueRepository venueRepository,
            IRedisCacheService redisCache,
            IApiFootballClient apiFootballClient,
            ILeagueSeasonRepository leagueSeasonRepository,
            ILogger<FixtureService> logger)
        {
            _fixtureRepository = fixtureRepository;
            _matchDetailsRepository = matchDetailsRepository;
            _predictionRepository = predictionRepository;
            _oddsRepository = oddsRepository;
            _h2hRepository = h2hRepository;
            _teamRepository = teamRepository;
            _leagueRepository = leagueRepository;
            _venueRepository = venueRepository;
            _redisCache = redisCache;
            _apiFootballClient = apiFootballClient;
            _leagueSeasonRepository = leagueSeasonRepository;
            _logger = logger;
        }

        public async Task<IEnumerable<FixtureDto>> GetFixturesAsync(DateTime? date, DateTime? startDate, DateTime? endDate, int? leagueId, int? teamId)
        {
            var version = await _redisCache.GetLongAsync("v:fixtures:list");

            // Build cache key from parameters
            var cacheKey = $"fixtures:list:v{version}:{date?.ToString("yyyyMMdd") ?? "null"}:{startDate?.ToString("yyyyMMdd") ?? "null"}:{endDate?.ToString("yyyyMMdd") ?? "null"}:{leagueId ?? 0}:{teamId ?? 0}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<FixtureDto>>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            IEnumerable<Fixture> fixtures;

            if (startDate.HasValue && endDate.HasValue)
            {
                fixtures = await _fixtureRepository.GetByDateRangeFilteredAsync(startDate.Value, endDate.Value, leagueId, teamId);
            }
            else
            {
                var targetDate = date ?? DateTime.Today;
                fixtures = await _fixtureRepository.GetByDateFilteredAsync(targetDate, leagueId, teamId);
            }

            fixtures = await SanitizeImpossibleLiveStatusesAsync(fixtures);
            var result = await MapToDtoListAsync(fixtures);
            var resultList = result.ToList();

            var ttl = GetFixturesCacheTtl(date, startDate, endDate);
            var serialized = JsonSerializer.Serialize(resultList, JsonSerializeOptions);
            await _redisCache.SetStringAsync(cacheKey, serialized, ttl);

            return resultList;
        }

        public async Task<IEnumerable<FixtureDto>> GetNext24HoursMatchesAsync()
        {
            var version = await _redisCache.GetLongAsync("v:fixtures:list");
            var cacheKey = $"fixtures:next-24h:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<FixtureDto>>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var now = DateTime.UtcNow;
            var next24h = now.AddHours(24);
            
            // Fetch all fixtures in next 24h first
            var allFixturesInRange = await _fixtureRepository.GetByDateRangeAsync(now, next24h);
            
            // Filter only fixtures that are upcoming (not started yet) and sort by date
            var upcomingFixtures = allFixturesInRange
                .Where(f => f.Date > now)
                .OrderBy(f => f.Date)
                .ToList();

            var result = await MapToDtoListAsync(upcomingFixtures);
            var resultList = result.ToList();

            // Cache for 30 seconds
            await _redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(resultList, JsonSerializeOptions), TimeSpan.FromSeconds(30));

            return resultList;
        }

        private static TimeSpan GetFixturesCacheTtl(DateTime? date, DateTime? startDate, DateTime? endDate)
        {
            if (startDate.HasValue && endDate.HasValue)
            {
                var today = DateTime.Today;
                if (endDate.Value.Date < today) return TimeSpan.FromMinutes(10);
                if (startDate.Value.Date > today) return TimeSpan.FromMinutes(5);
                return TimeSpan.FromSeconds(30);
            }

            var target = (date ?? DateTime.Today).Date;
            var todayDate = DateTime.Today;
            if (target < todayDate) return TimeSpan.FromMinutes(10);
            if (target > todayDate) return TimeSpan.FromMinutes(5);
            return TimeSpan.FromSeconds(30);
        }

        public async Task<IEnumerable<FixtureDto>> GetRecentByTeamIdAsync(int teamId, int limit = 10, int? season = null, int? leagueId = null)
        {
            var fixtures = await _fixtureRepository.GetRecentByTeamIdAsync(teamId, limit, season, leagueId);
            return await MapToDtoListAsync(fixtures);
        }

        public async Task<FixtureDto?> GetFixtureByIdAsync(int id)
        {
            Fixture? fixture = null;
            // First check if it's live in Redis
            var cacheKey = $"fixture:live:{id}";
            var fixtureJson = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(fixtureJson))
            {
                fixture = JsonSerializer.Deserialize<Fixture>(fixtureJson);
            }

            // Otherwise get from DB
            if (fixture == null)
            {
                fixture = await _fixtureRepository.GetByIdAsync(id);
            }

            // Fallback to external API if not found in Redis or DB
            if (fixture == null)
            {
                fixture = await _apiFootballClient.GetFixtureByIdAsync(id);
                if (fixture != null)
                {
                    // Save to DB for subsequent requests
                    await _fixtureRepository.UpsertAsync(fixture);
                    await _redisCache.IncrementAsync("v:fixtures:list");
                    await _redisCache.IncrementAsync($"v:league-season:{fixture.LeagueId}:{fixture.Season}");
                    await _redisCache.IncrementAsync($"v:team:{fixture.HomeTeamId}");
                    await _redisCache.IncrementAsync($"v:team:{fixture.AwayTeamId}");
                }
            }

            if (fixture == null) return null;

            fixture = (await SanitizeImpossibleLiveStatusesAsync(new[] { fixture })).FirstOrDefault();
            if (fixture == null) return null;

            return await MapToDtoAsync(fixture);
        }

        public async Task<MatchDetails?> GetMatchDetailsAsync(int fixtureId)
        {
            var versionKey = $"v:fixture:{fixtureId}";
            var version = await _redisCache.GetLongAsync(versionKey);
            var cacheKey = $"matchdetails:{fixtureId}:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                var cachedDetails = JsonSerializer.Deserialize<MatchDetails>(cached, JsonOptions);
                if (cachedDetails != null)
                {
                    await TryRefreshFixtureFromApiIfStaleAsync(fixtureId, cachedDetails);
                    return cachedDetails;
                }
            }

            var details = await _matchDetailsRepository.GetByFixtureIdAsync(fixtureId);
            
            if (details != null && HasSubstantialMatchDetails(details))
            {
                var ttl = await GetMatchDetailsCacheTtlAsync(fixtureId);
                var serialized = JsonSerializer.Serialize(details, JsonSerializeOptions);
                await _redisCache.SetStringAsync(cacheKey, serialized, ttl);
                await TryRefreshFixtureFromApiIfStaleAsync(fixtureId, details);
                return details;
            }

            try 
            {
                var fresh = await _apiFootballClient.GetMatchDetailsAsync(fixtureId);
                if (fresh != null && HasSubstantialMatchDetails(fresh))
                {
                    await _matchDetailsRepository.UpsertAsync(fresh);
                    var newVersion = await _redisCache.IncrementAsync(versionKey);
                    var ttl = await GetMatchDetailsCacheTtlAsync(fixtureId);
                    var newCacheKey = $"matchdetails:{fixtureId}:v{newVersion}";
                    var serialized = JsonSerializer.Serialize(fresh, JsonSerializeOptions);
                    await _redisCache.SetStringAsync(newCacheKey, serialized, ttl);

                    // If the details already have a score (especially full time) but the fixture in the DB is stale (NS/no score),
                    // refresh the fixture so the UI shows the correct result.
                    await TryRefreshFixtureFromApiIfStaleAsync(fixtureId, fresh);

                    return fresh;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "API Fallback failed for fixture {FixtureId}", fixtureId);
            }

            if (details == null)
            {
                details = new MatchDetails { FixtureId = fixtureId };
            }

            return details;
        }

        private async Task TryRefreshFixtureFromApiIfStaleAsync(int fixtureId, MatchDetails details)
        {
            // Only run when the details suggest the match has finished or has a score
            var hasAnyScore =
                details?.Score?.Fulltime?.Home != null || details?.Score?.Fulltime?.Away != null ||
                details?.Score?.Halftime?.Home != null || details?.Score?.Halftime?.Away != null ||
                details?.Score?.ExtraTime?.Home != null || details?.Score?.ExtraTime?.Away != null ||
                details?.Score?.Penalty?.Home != null || details?.Score?.Penalty?.Away != null;

            if (!hasAnyScore) return;

            try
            {
                var dbFixture = await _fixtureRepository.GetByIdAsync(fixtureId);
                var isStale =
                    dbFixture == null ||
                    string.Equals(dbFixture.Status, "NS", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(dbFixture.Status, "TBD", StringComparison.OrdinalIgnoreCase) ||
                    (dbFixture.HomeScore == null && dbFixture.AwayScore == null);

                if (!isStale) return;

                var freshFixture = await _apiFootballClient.GetFixtureByIdAsync(fixtureId);
                if (freshFixture == null) return;

                await _fixtureRepository.UpsertAsync(freshFixture);
                await _redisCache.IncrementAsync("v:fixtures:list");
                await _redisCache.IncrementAsync($"v:fixture:{fixtureId}");
                await _redisCache.IncrementAsync($"v:league-season:{freshFixture.LeagueId}:{freshFixture.Season}");
                await _redisCache.IncrementAsync($"v:team:{freshFixture.HomeTeamId}");
                await _redisCache.IncrementAsync($"v:team:{freshFixture.AwayTeamId}");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "TryRefreshFixtureFromApiIfStaleAsync failed for fixture {FixtureId}", fixtureId);
            }
        }

        private async Task<TimeSpan> GetMatchDetailsCacheTtlAsync(int fixtureId)
        {
            var liveKey = $"fixture:live:{fixtureId}";
            var isLive = !string.IsNullOrWhiteSpace(await _redisCache.GetStringAsync(liveKey));
            return isLive ? TimeSpan.FromSeconds(15) : TimeSpan.FromMinutes(10);
        }

        private static bool HasSubstantialMatchDetails(MatchDetails details)
        {
            if (details.Events.Any() || details.Statistics.Any()) return true;
            if (details.Lineups?.Home?.StartingXI?.Any() == true || details.Lineups?.Away?.StartingXI?.Any() == true) return true;

            var score = details.Score;
            return score.Halftime.Home != null || score.Halftime.Away != null
                   || score.Fulltime.Home != null || score.Fulltime.Away != null
                   || score.ExtraTime.Home != null || score.ExtraTime.Away != null
                   || score.Penalty.Home != null || score.Penalty.Away != null;
        }

        private static readonly TimeSpan ReadyLeaguesCacheTtl = TimeSpan.FromSeconds(30);
        private const string ReadyLeagueIdsCacheKey = "meta:ready_league_ids";

        public async Task<IEnumerable<FixtureDto>> GetLiveFixturesAsync()
        {
            // Check for cached result first (fast path)
            var resultCacheKey = "fixtures:live:result";
            var cachedResult = await _redisCache.GetStringAsync(resultCacheKey);
            if (!string.IsNullOrEmpty(cachedResult))
            {
                var readyLeagueIds = await GetReadyLeagueIdsCachedAsync();
                var deserialized = JsonSerializer.Deserialize<List<FixtureDto>>(cachedResult, JsonOptions);
                if (deserialized != null)
                {
                    return deserialized.Where(d => readyLeagueIds.Contains(d.LeagueId)).ToList();
                }
            }

            var readyLeagueIds2 = await GetReadyLeagueIdsCachedAsync();

            var liveSetKey = "fixtures:live:ids";
            var liveIds = (await _redisCache.GetSetMembersAsync(liveSetKey)).ToList();
            if (liveIds.Count == 0)
            {
                var liveKeysFallback = (await _redisCache.GetKeysByPatternAsync("fixture:live:*")).ToList();
                if (liveKeysFallback.Count > 0)
                {
                    liveIds = liveKeysFallback
                        .Select(k => k.Split(':').LastOrDefault())
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x!)
                        .Distinct()
                        .ToList();

                    await _redisCache.AddToSetAsync(liveSetKey, liveIds, TimeSpan.FromMinutes(2));
                }
            }

            var liveKeys = liveIds.Select(id => $"fixture:live:{id}").ToList();
            var liveFixtures = new List<Fixture>();
            
            if (liveKeys.Count > 0)
            {
                var values = await _redisCache.GetStringsAsync(liveKeys);
                foreach (var kv in values)
                {
                    if (!string.IsNullOrEmpty(kv.Value))
                    {
                        var fixture = JsonSerializer.Deserialize<Fixture>(kv.Value);
                        if (fixture != null)
                        {
                            liveFixtures.Add(fixture);
                        }
                    }
                    else
                    {
                        var id = kv.Key.Split(':').LastOrDefault();
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            await _redisCache.RemoveFromSetAsync(liveSetKey, new[] { id });
                        }
                    }
                }
            }

            // Filter: only keep fixtures from fully crawled leagues
            liveFixtures = liveFixtures.Where(f => readyLeagueIds2.Contains(f.LeagueId)).ToList();

            // Fallback: If redis has no live fixtures, attempt to get them directly from DB or Api
            if (!liveFixtures.Any())
            {
                try
                {
                    var liveFromApi = await _apiFootballClient.GetLiveFixturesAsync();
                    if (liveFromApi != null && liveFromApi.Any())
                    {
                        var filteredLive = liveFromApi
                            .Where(f => readyLeagueIds2.Contains(f.LeagueId))
                            .ToList();

                        // Cache all live fixtures in parallel
                        var cacheTasks = filteredLive.Select(fixture =>
                        {
                            var key = $"fixture:live:{fixture.Id}";
                            var json = JsonSerializer.Serialize(fixture);
                            return _redisCache.SetStringAsync(key, json, TimeSpan.FromMinutes(5));
                        });
                        await Task.WhenAll(cacheTasks);
                        await _redisCache.AddToSetAsync(liveSetKey, filteredLive.Select(x => x.Id.ToString()), TimeSpan.FromMinutes(2));

                        liveFixtures.AddRange(filteredLive);
                    }
                }
                catch
                {
                    // Ignore API errors in fallback
                }
            }

            // Last fallback: if Redis/API return no live data, read today's fixtures from the DB and filter by live status.
            if (!liveFixtures.Any())
            {
                try
                {
                    var todayFixtures = (await _fixtureRepository.GetByDateFilteredAsync(DateTime.Today, null, null)).ToList();
                    var liveStatuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "Live", "LIVE", "1H", "2H", "HT", "ET", "BT", "P", "SUSP", "INT"
                    };

                    var dbLive = todayFixtures
                        .Where(f => liveStatuses.Contains(f.Status ?? string.Empty))
                        .Where(f => readyLeagueIds2.Contains(f.LeagueId))
                        .ToList();

                    liveFixtures.AddRange(dbLive);
                }
                catch
                {
                    // ignore
                }
            }
            
            var result = (await MapToDtoListAsync(liveFixtures)).ToList();

            // Cache the assembled result for 10 seconds
            var serialized = JsonSerializer.Serialize(result, JsonSerializeOptions);
            await _redisCache.SetStringAsync(resultCacheKey, serialized, TimeSpan.FromSeconds(10));

            return result;
        }

        public async Task<MatchPrediction?> GetPredictionAsync(int fixtureId)
        {
            var versionKey = $"v:fixture:{fixtureId}";
            var version = await _redisCache.GetLongAsync(versionKey);
            var cacheKey = $"prediction:{fixtureId}:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<MatchPrediction>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var prediction = await _predictionRepository.GetByFixtureIdAsync(fixtureId);
            if (prediction != null)
            {
                var serialized = JsonSerializer.Serialize(prediction, JsonSerializeOptions);
                await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(10));
                return prediction;
            }

            var fresh = await _apiFootballClient.GetPredictionAsync(fixtureId);
            if (fresh != null)
            {
                await _predictionRepository.UpsertAsync(fresh);
                var newVersion = await _redisCache.IncrementAsync(versionKey);
                var newCacheKey = $"prediction:{fixtureId}:v{newVersion}";
                var serialized = JsonSerializer.Serialize(fresh, JsonSerializeOptions);
                await _redisCache.SetStringAsync(newCacheKey, serialized, TimeSpan.FromMinutes(10));
                return fresh;
            }

            return null;
        }

        public async Task<MatchOdds?> GetOddsAsync(int fixtureId)
        {
            var versionKey = $"v:fixture:{fixtureId}";
            var version = await _redisCache.GetLongAsync(versionKey);
            var cacheKey = $"odds:{fixtureId}:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<MatchOdds>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var odds = await _oddsRepository.GetByFixtureIdAsync(fixtureId);
            if (odds != null)
            {
                var serialized = JsonSerializer.Serialize(odds, JsonSerializeOptions);
                await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(10));
                return odds;
            }

            var fresh = await _apiFootballClient.GetOddsAsync(fixtureId);
            if (fresh != null)
            {
                await _oddsRepository.UpsertAsync(fresh);
                var newVersion = await _redisCache.IncrementAsync(versionKey);
                var newCacheKey = $"odds:{fixtureId}:v{newVersion}";
                var serialized = JsonSerializer.Serialize(fresh, JsonSerializeOptions);
                await _redisCache.SetStringAsync(newCacheKey, serialized, TimeSpan.FromMinutes(10));
                return fresh;
            }

            return null;
        }

        public async Task<MatchH2HDto?> GetH2HAsync(int teamId1, int teamId2)
        {
            var a = Math.Min(teamId1, teamId2);
            var b = Math.Max(teamId1, teamId2);
            var h2hId = $"{a}-{b}";

            var va = await _redisCache.GetLongAsync($"v:team:{a}");
            var vb = await _redisCache.GetLongAsync($"v:team:{b}");
            var cacheKey = $"h2h:{a}:{b}:v{va}-{vb}";
            var cachedJson = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cachedJson))
            {
                var deserialized = JsonSerializer.Deserialize<MatchH2HDto>(cachedJson, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            MatchH2H? cached = null;
            try
            {
                cached = await _h2hRepository.GetByIdAsync(h2hId);
            }
            catch
            {
            }

            if (cached?.Fixtures?.Count > 0)
            {
                var cachedDtos = (await MapToDtoListAsync(cached.Fixtures)).ToList();
                var dto = new MatchH2HDto { Id = h2hId, Fixtures = cachedDtos };
                await _redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(dto, JsonSerializeOptions), TimeSpan.FromMinutes(30));
                return dto;
            }

            var fixtures = (await _fixtureRepository.GetH2HByTeamsAsync(a, b)).ToList();
            if (fixtures.Count == 0)
            {
                var fresh = await _apiFootballClient.GetH2HAsync(h2hId);
                if (fresh?.Fixtures?.Count > 0)
                {
                    await _h2hRepository.UpsertAsync(fresh);
                    var freshDtos = (await MapToDtoListAsync(fresh.Fixtures)).ToList();
                    var dto = new MatchH2HDto { Id = h2hId, Fixtures = freshDtos };
                    await _redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(dto, JsonSerializeOptions), TimeSpan.FromMinutes(30));
                    return dto;
                }

                return null;
            }

            await _h2hRepository.UpsertAsync(new MatchH2H { Id = h2hId, Fixtures = fixtures });
            var dtos = (await MapToDtoListAsync(fixtures)).ToList();
            var resultDto = new MatchH2HDto { Id = h2hId, Fixtures = dtos };
            await _redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(resultDto, JsonSerializeOptions), TimeSpan.FromMinutes(30));
            return resultDto;
        }

        private async Task<IEnumerable<FixtureDto>> MapToDtoListAsync(IEnumerable<Fixture> fixtures)
        {
            if (fixtures == null || !fixtures.Any()) return new List<FixtureDto>();

            var dtos = new List<FixtureDto>();
            var teamIds = fixtures.SelectMany(f => new[] { f.HomeTeamId, f.AwayTeamId }).Distinct().ToList();
            var leagueIds = fixtures.Select(f => f.LeagueId).Distinct().ToList();
            var needVenueLookup = fixtures.Any(f =>
                (string.IsNullOrWhiteSpace(f.VenueName) && string.IsNullOrWhiteSpace(f.VenueCity)) &&
                f.VenueId.HasValue && f.VenueId.Value > 0);
            var venueIds = needVenueLookup
                ? fixtures.Where(f => f.VenueId.HasValue && f.VenueId.Value > 0).Select(f => f.VenueId!.Value).Distinct().ToList()
                : new List<int>();

            // Fetch teams and leagues in parallel
            var teamsTask = _teamRepository.GetByIdsAsync(teamIds);
            var leaguesTask = _leagueRepository.GetByIdsAsync(leagueIds);
            var venuesTask = venueIds.Count > 0 ? _venueRepository.GetByIdsAsync(venueIds) : Task.FromResult<IEnumerable<Venue>>(Array.Empty<Venue>());
            await Task.WhenAll(teamsTask, leaguesTask, venuesTask);

            var teamDict = (await teamsTask).ToDictionary(t => t.Id);
            var leagueDict = (await leaguesTask).ToDictionary(l => l.Id);
            var venueDict = (await venuesTask).ToDictionary(v => v.Id);

            foreach (var fixture in fixtures)
            {
                teamDict.TryGetValue(fixture.HomeTeamId, out var homeTeam);
                teamDict.TryGetValue(fixture.AwayTeamId, out var awayTeam);
                leagueDict.TryGetValue(fixture.LeagueId, out var league);
                Venue? venue = null;
                if (fixture.VenueId.HasValue && fixture.VenueId.Value > 0)
                {
                    venueDict.TryGetValue(fixture.VenueId.Value, out venue);
                }

                dtos.Add(new FixtureDto
                {
                    Id = fixture.Id,
                    LeagueId = fixture.LeagueId,
                    LeagueName = league?.Name ?? "Unknown League",
                    LeagueLogo = league?.Logo ?? "",
                    Season = fixture.Season,
                    Round = fixture.Round,
                    Group = fixture.Group,
                    Date = fixture.Date,
                    Status = fixture.Status,
                    Elapsed = fixture.Elapsed,
                    HomeTeamId = fixture.HomeTeamId,
                    HomeTeamName = homeTeam?.Name ?? "Unknown Team",
                    HomeTeamLogo = homeTeam?.Logo ?? "",
                    AwayTeamId = fixture.AwayTeamId,
                    AwayTeamName = awayTeam?.Name ?? "Unknown Team",
                    AwayTeamLogo = awayTeam?.Logo ?? "",
                    HomeScore = fixture.HomeScore,
                    AwayScore = fixture.AwayScore,
                    VenueId = fixture.VenueId,
                    VenueName = !string.IsNullOrWhiteSpace(fixture.VenueName) ? fixture.VenueName : (venue?.Name ?? string.Empty),
                    VenueCity = !string.IsNullOrWhiteSpace(fixture.VenueCity) ? fixture.VenueCity : (venue?.City ?? string.Empty),
                    Referee = fixture.Referee
                });
            }
            return dtos;
        }

        private async Task<FixtureDto> MapToDtoAsync(Fixture fixture)
        {
            // Fetch team/league data in parallel instead of sequential
            var homeTeamTask = _teamRepository.GetByIdAsync(fixture.HomeTeamId);
            var awayTeamTask = _teamRepository.GetByIdAsync(fixture.AwayTeamId);
            var leagueTask = _leagueRepository.GetByIdAsync(fixture.LeagueId);
            var venueId = fixture.VenueId.GetValueOrDefault();
            var needVenueLookup = (string.IsNullOrWhiteSpace(fixture.VenueName) && string.IsNullOrWhiteSpace(fixture.VenueCity)) &&
                                  venueId > 0;
            var venueTask = needVenueLookup
                ? _venueRepository.GetByIdAsync(venueId)
                : Task.FromResult<Venue>(null!);
            await Task.WhenAll(homeTeamTask, awayTeamTask, leagueTask, venueTask);

            var homeTeam = await homeTeamTask;
            var awayTeam = await awayTeamTask;
            var league = await leagueTask;
            Venue? venue = null;
            if (needVenueLookup)
            {
                venue = await venueTask;
            }

            return new FixtureDto
            {
                Id = fixture.Id,
                LeagueId = fixture.LeagueId,
                LeagueName = league?.Name ?? "Unknown League",
                LeagueLogo = league?.Logo ?? "",
                Season = fixture.Season,
                Round = fixture.Round,
                Group = fixture.Group,
                Date = fixture.Date,
                Status = fixture.Status,
                Elapsed = fixture.Elapsed,
                HomeTeamId = fixture.HomeTeamId,
                HomeTeamName = homeTeam?.Name ?? "Unknown Team",
                HomeTeamLogo = homeTeam?.Logo ?? "",
                AwayTeamId = fixture.AwayTeamId,
                AwayTeamName = awayTeam?.Name ?? "Unknown Team",
                AwayTeamLogo = awayTeam?.Logo ?? "",
                HomeScore = fixture.HomeScore,
                AwayScore = fixture.AwayScore,
                VenueId = fixture.VenueId,
                VenueName = !string.IsNullOrWhiteSpace(fixture.VenueName) ? fixture.VenueName : (venue?.Name ?? string.Empty),
                VenueCity = !string.IsNullOrWhiteSpace(fixture.VenueCity) ? fixture.VenueCity : (venue?.City ?? string.Empty),
                Referee = fixture.Referee
            };
        }

        private async Task<List<Fixture>> SanitizeImpossibleLiveStatusesAsync(IEnumerable<Fixture> fixtures)
        {
            var list = fixtures?.ToList() ?? new List<Fixture>();
            if (list.Count == 0) return list;

            var nowUtc = DateTime.UtcNow;
            var staleLive = list
                .Where(f => IsLiveStatus(f.Status))
                .Where(f => HasExceededMaxLiveWindow(f, nowUtc))
                .ToList();

            if (staleLive.Count == 0) return list;

            var currentLiveIds = await LoadCurrentLiveIdsAsync();
            var staleIds = staleLive
                .Where(f => !currentLiveIds.Contains(f.Id))
                .Select(f => f.Id)
                .Distinct()
                .ToList();

            if (staleIds.Count == 0) return list;

            var detailsMap = await LoadMatchDetailsMapAsync(staleIds);
            foreach (var fixture in staleLive)
            {
                if (currentLiveIds.Contains(fixture.Id)) continue;
                detailsMap.TryGetValue(fixture.Id, out var details);
                FinalizeImpossibleLiveFixture(fixture, details);
            }

            return list;
        }

        private async Task<Dictionary<int, MatchDetails?>> LoadMatchDetailsMapAsync(IEnumerable<int> fixtureIds)
        {
            var ids = fixtureIds.Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<int, MatchDetails?>();

            try
            {
                var details = await _matchDetailsRepository.GetByFixtureIdsAsync(ids);
                return details
                    .Where(d => d != null)
                    .GroupBy(d => d.FixtureId)
                    .ToDictionary(g => g.Key, g => g.LastOrDefault());
            }
            catch
            {
                return new Dictionary<int, MatchDetails?>();
            }
        }

        private async Task<HashSet<int>> LoadCurrentLiveIdsAsync()
        {
            var ids = new HashSet<int>();
            var members = (await _redisCache.GetSetMembersAsync(LiveFixtureIdsCacheKey)).ToList();

            if (members.Count == 0)
            {
                var keys = (await _redisCache.GetKeysByPatternAsync("fixture:live:*")).ToList();
                foreach (var key in keys)
                {
                    var parts = key.Split(':');
                    if (parts.Length < 3) continue;
                    if (int.TryParse(parts[^1], out var fallbackId) && fallbackId > 0)
                    {
                        ids.Add(fallbackId);
                    }
                }

                return ids;
            }

            var parsedIds = new List<int>(members.Count);
            foreach (var member in members)
            {
                if (int.TryParse(member, out var id) && id > 0)
                {
                    parsedIds.Add(id);
                    ids.Add(id);
                }
            }

            var keysToCheck = parsedIds.Select(id => $"fixture:live:{id}").ToList();
            var values = await _redisCache.GetStringsAsync(keysToCheck);
            var missingMembers = new List<string>();
            foreach (var id in parsedIds)
            {
                if (!values.TryGetValue($"fixture:live:{id}", out var json) || string.IsNullOrWhiteSpace(json))
                {
                    ids.Remove(id);
                    missingMembers.Add(id.ToString());
                }
            }

            if (missingMembers.Count > 0)
            {
                await _redisCache.RemoveFromSetAsync(LiveFixtureIdsCacheKey, missingMembers);
            }

            return ids;
        }

        private static bool IsLiveStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return false;
            return LiveStatuses.Contains(status.Trim());
        }

        private static bool HasExceededMaxLiveWindow(Fixture fixture, DateTime nowUtc)
        {
            if (fixture.Date == DateTime.MinValue) return false;
            return fixture.Date <= nowUtc - MaxSaneLiveDuration;
        }

        private static void FinalizeImpossibleLiveFixture(Fixture fixture, MatchDetails? details)
        {
            fixture.Status = InferFinishedStatus(details);
            fixture.Elapsed = Math.Max(fixture.Elapsed, 90);

            var fulltime = details?.Score?.Fulltime;
            if (fulltime?.Home != null) fixture.HomeScore = fulltime.Home;
            if (fulltime?.Away != null) fixture.AwayScore = fulltime.Away;
        }

        private static string InferFinishedStatus(MatchDetails? details)
        {
            if (details?.Score?.Penalty?.Home != null || details?.Score?.Penalty?.Away != null) return "PEN";
            if (details?.Score?.ExtraTime?.Home != null || details?.Score?.ExtraTime?.Away != null) return "AET";
            return "FT";
        }

        /// <summary>
        /// Gets the fully crawled leagueIds, cached in Redis for 30 seconds to avoid querying MongoDB constantly.
        /// </summary>
        private async Task<HashSet<int>> GetReadyLeagueIdsCachedAsync()
        {
            var cached = await _redisCache.GetStringAsync(ReadyLeagueIdsCacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                return JsonSerializer.Deserialize<HashSet<int>>(cached) ?? new HashSet<int>();
            }

            var ids = await _leagueSeasonRepository.GetReadyLeagueIdsAsync();
            var serialized = JsonSerializer.Serialize(ids);
            await _redisCache.SetStringAsync(ReadyLeagueIdsCacheKey, serialized, ReadyLeaguesCacheTtl);
            return ids;
        }
    }
}
