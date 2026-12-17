using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using MainApp.Domain.Entities;
using Microsoft.Extensions.Options;

namespace MainApp.Application.Services
{
    public sealed class WorldCupService
    {
        private readonly IOptionsSnapshot<WorldCupOptions> _options;
        private readonly IRedisCacheService _redisCache;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IStandingRepository _standingRepository;
        private readonly ITopScorerRepository _topScorerRepository;
        private readonly IWorldCupDigestItemRepository _digestRepository;
        private readonly NewsService _newsService;
        private readonly ISyncTrackingRepository _syncTrackingRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly ILeagueRepository _leagueRepository;
        private readonly IVenueRepository _venueRepository;

        public WorldCupService(
            IOptionsSnapshot<WorldCupOptions> options,
            IRedisCacheService redisCache,
            IFixtureRepository fixtureRepository,
            IStandingRepository standingRepository,
            ITopScorerRepository topScorerRepository,
            IWorldCupDigestItemRepository digestRepository,
            NewsService newsService,
            ISyncTrackingRepository syncTrackingRepository,
            ITeamRepository teamRepository,
            ILeagueRepository leagueRepository,
            IVenueRepository venueRepository)
        {
            _options = options;
            _redisCache = redisCache;
            _fixtureRepository = fixtureRepository;
            _standingRepository = standingRepository;
            _topScorerRepository = topScorerRepository;
            _digestRepository = digestRepository;
            _newsService = newsService;
            _syncTrackingRepository = syncTrackingRepository;
            _teamRepository = teamRepository;
            _leagueRepository = leagueRepository;
            _venueRepository = venueRepository;
        }

        public async Task<WorldCupOverviewDto> GetOverviewAsync(int? leagueId = null, int? season = null, DateTime? startDate = null, DateTime? endDate = null, int fixturesLimit = 200, string? round = null)
        {
            var resolvedLeagueId = leagueId ?? _options.Value.LeagueId;
            var resolvedSeason = season ?? _options.Value.Season;
            var nowUtc = DateTime.UtcNow;

            var start = (startDate ?? nowUtc.Date.AddDays(-1)).Date;
            var end = (endDate ?? nowUtc.Date.AddDays(14)).Date.AddDays(1).AddTicks(-1);
            if (end < start)
            {
                (start, end) = (end.Date, start.Date.AddDays(1).AddTicks(-1));
            }

            fixturesLimit = Math.Clamp(fixturesLimit, 1, 1000);

            var cacheKey = $"worldcup:overview:v2:{resolvedLeagueId}:{resolvedSeason}:{start:yyyyMMdd}:{end:yyyyMMdd}:{fixturesLimit}:{round ?? "all"}";
            var cachedDto = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cachedDto))
            {
                var deserialized = System.Text.Json.JsonSerializer.Deserialize<WorldCupOverviewDto>(cachedDto);
                if (deserialized != null)
                {
                    return deserialized;
                }
            }

            var worldCupFixtures = (await _fixtureRepository.GetByLeagueSeasonAndDateRangeAsync(resolvedLeagueId, resolvedSeason, start, end))
                .OrderBy(f => f.Date)
                .ToList();

            if (!string.IsNullOrWhiteSpace(round))
            {
                var roundTrimmed = round.Trim();
                worldCupFixtures = worldCupFixtures
                    .Where(f =>
                        string.Equals(f.Round, roundTrimmed, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(f.Round) && f.Round.Contains(roundTrimmed, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            worldCupFixtures = worldCupFixtures.Take(fixturesLimit).ToList();

            var standingsTracking = await _syncTrackingRepository.GetAsync("FixturesAndStandings", resolvedLeagueId, resolvedSeason);
            var playersTracking = await _syncTrackingRepository.GetAsync("TopScorers", resolvedLeagueId, resolvedSeason);

            var dto = new WorldCupOverviewDto
            {
                LeagueId = resolvedLeagueId,
                Season = resolvedSeason,
                Timezone = _options.Value.Timezone,
                GeneratedAtUtc = nowUtc,
                FeatureFlags = new WorldCupFeatureFlags
                {
                    Digest = _options.Value.FeatureFlags.Digest,
                    EditorialNews = _options.Value.FeatureFlags.EditorialNews,
                    Bracket = _options.Value.FeatureFlags.Bracket,
                    BestThirdPlaced = _options.Value.FeatureFlags.BestThirdPlaced
                },
                FixturesSyncedAtUtc = standingsTracking?.LastSyncAt,
                StandingsSyncedAtUtc = standingsTracking?.LastSyncAt,
                PlayersSyncedAtUtc = playersTracking?.LastSyncAt,
                Fixtures = (await MapToFixtureDtoListAsync(worldCupFixtures)).ToList()
            };

            dto.Standings = await _standingRepository.GetByLeagueAndSeasonAsync(resolvedLeagueId, resolvedSeason);
            dto.Players = await _topScorerRepository.GetByLeagueAndSeasonAsync(resolvedLeagueId, resolvedSeason);

            var serialized = System.Text.Json.JsonSerializer.Serialize(dto);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(2)); // Cache for 2 minutes

            return dto;
        }

        public async Task<WorldCupBracketDto> GetBracketAsync(int? leagueId = null, int? season = null)
        {
            var resolvedLeagueId = leagueId ?? _options.Value.LeagueId;
            var resolvedSeason = season ?? _options.Value.Season;

            var cacheKey = $"worldcup:bracket:v2:{resolvedLeagueId}:{resolvedSeason}";
            var cachedDto = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cachedDto))
            {
                var deserialized = System.Text.Json.JsonSerializer.Deserialize<WorldCupBracketDto>(cachedDto);
                if (deserialized != null)
                {
                    return deserialized;
                }
            }

            var fixtures = (await _fixtureRepository.GetByLeagueAndSeasonAsync(resolvedLeagueId, resolvedSeason))
                .OrderBy(f => f.Date)
                .ToList();

            var knockoutFixtures = fixtures
                .Where(f => NormalizeKnockoutRoundKey(f.Round) != null)
                .ToList();

            var dtos = (await MapToFixtureDtoListAsync(knockoutFixtures)).ToList();

            var byRound = dtos
                .Select(dto => new { Key = NormalizeKnockoutRoundKey(dto.Round), Dto = dto })
                .Where(x => x.Key != null)
                .GroupBy(x => x.Key!)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Dto).OrderBy(x => x.Date).ToList());

            var rounds = new Dictionary<string, List<FixtureDto>>
            {
                ["r32"] = byRound.TryGetValue("r32", out var r32) ? r32 : new List<FixtureDto>(),
                ["r16"] = byRound.TryGetValue("r16", out var r16) ? r16 : new List<FixtureDto>(),
                ["qf"] = byRound.TryGetValue("qf", out var qf) ? qf : new List<FixtureDto>(),
                ["sf"] = byRound.TryGetValue("sf", out var sf) ? sf : new List<FixtureDto>(),
                ["final"] = byRound.TryGetValue("final", out var final) ? final : new List<FixtureDto>(),
                ["third_place"] = byRound.TryGetValue("third_place", out var third) ? third : new List<FixtureDto>()
            };

            var dto = new WorldCupBracketDto
            {
                LeagueId = resolvedLeagueId,
                Season = resolvedSeason,
                GeneratedAtUtc = DateTime.UtcNow,
                Rounds = rounds
            };

            var serialized = System.Text.Json.JsonSerializer.Serialize(dto);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(10)); // Cache for 10 minutes

            return dto;
        }

        public async Task<WorldCupDigestResponseDto> GetDigestAsync(int? leagueId = null, int? season = null, int limit = 20, DateTime? before = null)
        {
            var resolvedLeagueId = leagueId ?? _options.Value.LeagueId;
            var resolvedSeason = season ?? _options.Value.Season;
            limit = Math.Clamp(limit, 1, 100);

            var cacheKey = $"worldcup:digest:{resolvedLeagueId}:{resolvedSeason}:{limit}:{before?.ToString("yyyyMMddHHmmss") ?? "latest"}";
            var cachedDto = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cachedDto))
            {
                var deserialized = System.Text.Json.JsonSerializer.Deserialize<WorldCupDigestResponseDto>(cachedDto);
                if (deserialized != null)
                {
                    return deserialized;
                }
            }

            var items = (await _digestRepository.GetLatestAsync(resolvedLeagueId, resolvedSeason, limit, before)).ToList();
            var nextCursor = items.LastOrDefault()?.EventTime;

            var dto = new WorldCupDigestResponseDto
            {
                LeagueId = resolvedLeagueId,
                Season = resolvedSeason,
                Items = items,
                NextCursor = nextCursor,
                GeneratedAtUtc = DateTime.UtcNow
            };

            var serialized = System.Text.Json.JsonSerializer.Serialize(dto);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(1)); // Cache for 1 minute (high realtime priority)

            return dto;
        }

        public async Task<WorldCupNewsResponseDto> GetNewsAsync(string language, int? leagueId = null, int? season = null, int limit = 20, DateTime? before = null)
        {
            var resolvedLeagueId = leagueId ?? _options.Value.LeagueId;
            var resolvedSeason = season ?? _options.Value.Season;
            limit = Math.Clamp(limit, 1, 100);

            var resp = await _newsService.GetNewsAsync(language, "done", limit, before, "worldcup");

            var dto = new WorldCupNewsResponseDto
            {
                LeagueId = resolvedLeagueId,
                Season = resolvedSeason,
                Items = resp.Items,
                NextCursor = resp.NextCursor,
                GeneratedAtUtc = resp.GeneratedAtUtc
            };
            return dto;
        }

        private static string? NormalizeKnockoutRoundKey(string? round)
        {
            if (string.IsNullOrWhiteSpace(round)) return null;

            var normalized = round.Trim();

            if (normalized.Contains("Round of 32", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("1/16", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("32nd", StringComparison.OrdinalIgnoreCase))
            {
                return "r32";
            }
            if (normalized.Contains("Round of 16", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("8th Final", StringComparison.OrdinalIgnoreCase))
            {
                return "r16";
            }
            if (normalized.Contains("Quarter", StringComparison.OrdinalIgnoreCase)) return "qf";
            if (normalized.Contains("Semi", StringComparison.OrdinalIgnoreCase)) return "sf";
            if (normalized.Contains("3rd", StringComparison.OrdinalIgnoreCase) || normalized.Contains("Third", StringComparison.OrdinalIgnoreCase)) return "third_place";
            if (string.Equals(normalized, "Final", StringComparison.OrdinalIgnoreCase) ||
                (normalized.Contains("Final", StringComparison.OrdinalIgnoreCase) && 
                 !normalized.Contains("Semi", StringComparison.OrdinalIgnoreCase) && 
                 !normalized.Contains("Quarter", StringComparison.OrdinalIgnoreCase) &&
                 !normalized.Contains("8th", StringComparison.OrdinalIgnoreCase)))
            {
                return "final";
            }

            return null;
        }

        private async Task<IEnumerable<FixtureDto>> MapToFixtureDtoListAsync(IEnumerable<Fixture> fixtures)
        {
            var fixtureList = fixtures?.ToList() ?? new List<Fixture>();
            if (!fixtureList.Any()) return new List<FixtureDto>();

            var teamIds = fixtureList.SelectMany(f => new[] { f.HomeTeamId, f.AwayTeamId }).Distinct().ToList();
            var leagueIds = fixtureList.Select(f => f.LeagueId).Distinct().ToList();
            var venueIds = fixtureList.Where(f => f.VenueId.HasValue && f.VenueId.Value > 0).Select(f => f.VenueId!.Value).Distinct().ToList();

            var teamsTask = _teamRepository.GetByIdsAsync(teamIds);
            var leaguesTask = _leagueRepository.GetByIdsAsync(leagueIds);
            var venuesTask = venueIds.Count > 0 ? _venueRepository.GetByIdsAsync(venueIds) : Task.FromResult<IEnumerable<Venue>>(Array.Empty<Venue>());
            await Task.WhenAll(teamsTask, leaguesTask, venuesTask);

            var teamDict = (await teamsTask).ToDictionary(t => t.Id);
            var leagueDict = (await leaguesTask).ToDictionary(l => l.Id);
            var venueDict = (await venuesTask).ToDictionary(v => v.Id);

            var dtos = new List<FixtureDto>();

            foreach (var fixture in fixtureList)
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
    }
}
