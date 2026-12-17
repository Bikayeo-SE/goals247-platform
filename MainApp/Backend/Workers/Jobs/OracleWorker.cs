using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using MainApp.Domain.Entities;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public sealed class OracleWorker : BackgroundService
    {
        private const string CacheKey = "oracle:next24h";
        private const string FixtureCacheKeyPrefix = "oracle:fixture:";
        private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private static readonly JsonSerializerOptions DeserializerOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly ILogger<OracleWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly OracleWorkerOptions _options;

        public OracleWorker(
            ILogger<OracleWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<OracleWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("OracleWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("OracleWorker is disabled via configuration.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.StartupDelay, stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred executing OracleWorker.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "OracleWorker", "OuterLoop", ex);
                }

                await Task.Delay(_options.Interval, stoppingToken);
            }
        }

        private async Task RunOnceAsync(CancellationToken stoppingToken)
        {
            var nowUtc = DateTime.UtcNow;
            var windowEndUtc = nowUtc.AddHours(_options.WindowHours <= 0 ? 24 : _options.WindowHours);

            using var scope = _serviceProvider.CreateScope();
            var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
            var predictionRepo = scope.ServiceProvider.GetRequiredService<IMatchPredictionRepository>();
            var oddsRepo = scope.ServiceProvider.GetRequiredService<IMatchOddsRepository>();
            var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
            var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
            var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();
            var teamRepo = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
            var inferenceService = scope.ServiceProvider.GetRequiredService<OracleInferenceService>();


            // Cache readyLeagueIds in Redis for 30s to avoid querying MongoDB constantly
            var readyLeagueIds = await GetReadyLeagueIdsCachedAsync(redisCache, scope);

            var fixtures = (await fixtureRepo.GetByDateRangeAsync(nowUtc, windowEndUtc))
                .Where(f => f.Date >= nowUtc)
                .Where(f => readyLeagueIds.Contains(f.LeagueId))
                .OrderBy(f => f.Date)
                .ToList();

            if (_options.MaxFixturesPerRun > 0)
            {
                fixtures = fixtures.Take(_options.MaxFixturesPerRun).ToList();
            }

            var leagues = (await leagueRepo.GetByIdsAsync(fixtures.Select(f => f.LeagueId).Distinct().ToList()))
                .ToDictionary(x => x.Id, x => x);

            var teamIds = fixtures
                .SelectMany(f => new[] { f.HomeTeamId, f.AwayTeamId })
                .Distinct()
                .ToList();

            var teams = (await teamRepo.GetByIdsAsync(teamIds))
                .ToDictionary(x => x.Id, x => x);

            var items = new List<OraclePredictionItemDto>();

            foreach (var fixture in fixtures)
            {
                var metaKey = $"{FixtureCacheKeyPrefix}{fixture.Id}:meta";
                var meta = await ReadMetaAsync(redisCache, metaKey);

                var isHot = _options.HotWindowMinutes > 0 && fixture.Date <= nowUtc.AddMinutes(_options.HotWindowMinutes);
                var oddsRefreshMinutes = isHot ? Math.Max(1, _options.OddsRefreshMinutesHot) : Math.Max(1, _options.OddsRefreshMinutes);
                var predFullRefreshMinutes = isHot ? Math.Max(1, _options.PredictionFullRefreshMinutesHot) : Math.Max(1, _options.PredictionFullRefreshMinutes);

                var shouldRefreshOdds = meta.LastOddsFetchUtc == null || (nowUtc - meta.LastOddsFetchUtc.Value) >= TimeSpan.FromMinutes(oddsRefreshMinutes);
                var shouldRefreshPredFull = meta.LastPredictionFullFetchUtc == null || (nowUtc - meta.LastPredictionFullFetchUtc.Value) >= TimeSpan.FromMinutes(predFullRefreshMinutes);

                PredictionFullDto? predictionFull = null;
                MainApp.Domain.Entities.MatchPrediction? prediction = null;
                MainApp.Domain.Entities.MatchOdds? odds = null;

                if (shouldRefreshPredFull)
                {
                    try
                    {
                        predictionFull = await apiClient.GetPredictionFullAsync(fixture.Id, stoppingToken);
                        prediction = predictionFull?.Predictions;
                        if (prediction != null)
                        {
                            await predictionRepo.UpsertAsync(prediction);
                            await redisCache.IncrementAsync($"v:fixture:{fixture.Id}");
                        }
                        meta.LastPredictionFullFetchUtc = nowUtc;
                    }
                    catch (ApiFootballRateLimitException ex)
                    {
                        _logger.LogWarning(ex, "OracleWorker hit rate limit. Stop fetching prediction full for this run.");
                        break;
                    }
                }
                else
                {
                    prediction = await predictionRepo.GetByFixtureIdAsync(fixture.Id);
                }

                if (shouldRefreshOdds)
                {
                    try
                    {
                        odds = await apiClient.GetOddsAsync(fixture.Id, stoppingToken);
                        if (odds != null)
                        {
                            await oddsRepo.UpsertAsync(odds);
                            await redisCache.IncrementAsync($"v:fixture:{fixture.Id}");
                        }
                        meta.LastOddsFetchUtc = nowUtc;
                    }
                    catch (ApiFootballRateLimitException ex)
                    {
                        _logger.LogWarning(ex, "OracleWorker hit rate limit. Stop fetching odds for this run.");
                        break;
                    }
                }
                else
                {
                    odds = await oddsRepo.GetByFixtureIdAsync(fixture.Id);
                }

                var inferenceInput = predictionFull ?? (prediction == null ? null : new PredictionFullDto { FixtureId = fixture.Id, Predictions = prediction });
                var inferred = inferenceService.Infer(inferenceInput, odds, _options.TopScorelines);

                var league = leagues.TryGetValue(fixture.LeagueId, out var l) ? l : null;
                var homeTeam = teams.TryGetValue(fixture.HomeTeamId, out var ht) ? ht : null;
                var awayTeam = teams.TryGetValue(fixture.AwayTeamId, out var at) ? at : null;

                var ftTop = inferred.Scores.FullTime.FirstOrDefault();
                var max = Math.Max(inferred.Consensus.Home, Math.Max(inferred.Consensus.Draw, inferred.Consensus.Away));
                var inferredWinner = inferred.Consensus.Draw == max
                    ? "Draw"
                    : inferred.Consensus.Home == max
                        ? (homeTeam?.Name ?? string.Empty)
                        : (awayTeam?.Name ?? string.Empty);

                items.Add(new OraclePredictionItemDto
                {
                    FixtureId = fixture.Id,
                    KickoffUtc = fixture.Date,
                    LeagueId = fixture.LeagueId,
                    LeagueName = league?.Name ?? string.Empty,
                    LeagueLogo = league?.Logo ?? string.Empty,
                    Season = fixture.Season,
                    Round = fixture.Round,
                    HomeTeamId = fixture.HomeTeamId,
                    HomeTeamName = homeTeam?.Name ?? fixture.HomeTeamId.ToString(CultureInfo.InvariantCulture),
                    HomeTeamLogo = homeTeam?.Logo ?? string.Empty,
                    AwayTeamId = fixture.AwayTeamId,
                    AwayTeamName = awayTeam?.Name ?? fixture.AwayTeamId.ToString(CultureInfo.InvariantCulture),
                    AwayTeamLogo = awayTeam?.Logo ?? string.Empty,
                    PredictedWinner = string.IsNullOrWhiteSpace(prediction?.Winner?.Name) ? inferredWinner : prediction!.Winner!.Name,
                    WinOrDraw = prediction?.WinOrDraw,
                    PredictedFullTimeHome = ftTop?.Home ?? OraclePredictionHelpers.ParsePredictedScore(prediction?.Goals?.Home),
                    PredictedFullTimeAway = ftTop?.Away ?? OraclePredictionHelpers.ParsePredictedScore(prediction?.Goals?.Away),
                    Advice = prediction?.Advice,
                    Percent = prediction == null ? null : new OraclePredictionPercentDto
                    {
                        Home = prediction.Percent?.Home,
                        Draw = prediction.Percent?.Draw,
                        Away = prediction.Percent?.Away
                    },
                    Consensus = new OracleConsensusDto
                    {
                        Home = inferred.Consensus.Home,
                        Draw = inferred.Consensus.Draw,
                        Away = inferred.Consensus.Away,
                        ConfidenceScore = inferred.Consensus.ConfidenceScore,
                        ConfidenceLabel = inferred.Consensus.ConfidenceLabel,
                        Sources = inferred.Consensus.Sources
                    },
                    PredictedFtScore = ftTop == null ? null : new OracleScorelineDto
                    {
                        Home = ftTop.Home,
                        Away = ftTop.Away,
                        Probability = ftTop.Probability,
                        Source = ftTop.Source
                    }
                });

                if (shouldRefreshPredFull || shouldRefreshOdds)
                {
                    var fixtureCacheKey = $"{FixtureCacheKeyPrefix}{fixture.Id}";
                    var detail = new OracleFixtureDetailDto
                    {
                        GeneratedAtUtc = DateTime.UtcNow,
                        RefreshedAtUtc = DateTime.UtcNow,
                        Overview = items[^1],
                        Consensus = items[^1].Consensus ?? new OracleConsensusDto(),
                        Scores = new OracleScorePredictionsDto
                        {
                            FullTime = inferred.Scores.FullTime.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList(),
                            HalfTime = inferred.Scores.HalfTime.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList(),
                            SecondHalf = inferred.Scores.SecondHalf.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList()
                        },
                        PredictionFull = predictionFull,
                        Odds = odds == null ? null : new OracleOddsExcerptDto
                        {
                            BookmakersCount = odds.Bookmakers?.Count ?? 0,
                            Update = odds.Update,
                            MarketsAvailable = (odds.Bookmakers ?? new List<Bookmaker>())
                                .SelectMany(b => b.Bets ?? new List<Bet>())
                                .Select(b => b.Name)
                                .Where(n => !string.IsNullOrWhiteSpace(n))
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                                .ToList(),
                            MarketsUsed = new List<string> { "Match Winner", "Exact Score", "Correct Score - First Half", "Correct Score - Second Half" }
                        }
                    };

                    var serializedDetail = JsonSerializer.Serialize(detail, SerializerOptions);
                    await redisCache.SetStringAsync(fixtureCacheKey, serializedDetail, TimeSpan.FromMinutes(Math.Max(1, _options.DetailCacheTtlMinutes)));
                }

                await WriteMetaAsync(redisCache, metaKey, meta);

                if (_options.PerFixtureDelayMs > 0)
                {
                    await Task.Delay(_options.PerFixtureDelayMs, stoppingToken);
                }
            }

            var dto = new OracleNext24hDto
            {
                GeneratedAtUtc = DateTime.UtcNow,
                WindowStartUtc = nowUtc,
                WindowEndUtc = windowEndUtc,
                RefreshedAtUtc = DateTime.UtcNow,
                Items = items
            };

            var serialized = JsonSerializer.Serialize(dto, SerializerOptions);
            await redisCache.SetStringAsync(CacheKey, serialized, TimeSpan.FromMinutes(Math.Max(1, _options.CacheTtlMinutes)));
        }

        private static async Task<OracleFixtureMetaDto> ReadMetaAsync(IRedisCacheService redis, string key)
        {
            var metaStr = await redis.GetStringAsync(key);
            if (string.IsNullOrWhiteSpace(metaStr)) return new OracleFixtureMetaDto();

            var parsed = JsonSerializer.Deserialize<OracleFixtureMetaDto>(metaStr, DeserializerOptions);
            return parsed ?? new OracleFixtureMetaDto();
        }

        private static Task WriteMetaAsync(IRedisCacheService redis, string key, OracleFixtureMetaDto meta)
        {
            var serialized = JsonSerializer.Serialize(meta, SerializerOptions);
            return redis.SetStringAsync(key, serialized, TimeSpan.FromHours(24));
        }

        private static async Task<HashSet<int>> GetReadyLeagueIdsCachedAsync(IRedisCacheService redisCache, IServiceScope scope)
        {
            const string cacheKey = "meta:ready_league_ids";
            var cached = await redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                return JsonSerializer.Deserialize<HashSet<int>>(cached, DeserializerOptions) ?? new HashSet<int>();
            }

            var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
            var ids = await lsRepo.GetReadyLeagueIdsAsync();
            await redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(ids, SerializerOptions), TimeSpan.FromSeconds(30));
            return ids;
        }

        private sealed class OracleFixtureMetaDto
        {
            public DateTime? LastOddsFetchUtc { get; set; }
            public DateTime? LastPredictionFullFetchUtc { get; set; }
        }
    }
}
