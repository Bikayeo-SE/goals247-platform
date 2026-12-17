using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MainApp.Infrastructure.ExternalServices;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public class DailyDynamicWorker : BackgroundService
    {
        private readonly ILogger<DailyDynamicWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly DailyDynamicWorkerOptions _options;

        public DailyDynamicWorker(
            ILogger<DailyDynamicWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<DailyDynamicWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("DailyDynamicWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("DailyDynamicWorker is disabled.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.StartupDelay, stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var cycleHadSkipped = false;

                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    await rateLimitState.DelayIfBlockedAsync(stoppingToken);

                    var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
                    var httpOptions = scope.ServiceProvider.GetRequiredService<IOptions<ApiFootballHttpClientOptions>>().Value;
                    var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                    var standingsRepo = scope.ServiceProvider.GetRequiredService<IStandingRepository>();
                    var predictionRepo = scope.ServiceProvider.GetRequiredService<IMatchPredictionRepository>();
                    var oddsRepo = scope.ServiceProvider.GetRequiredService<IMatchOddsRepository>();
                    var topScorerRepo = scope.ServiceProvider.GetRequiredService<ITopScorerRepository>();
                    var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>();
                    var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
                    var errorLogRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    var tracker = new SyncTracker(syncRepo, _logger);

                    var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();

                    var currentYear = DateTime.UtcNow.Year;
                    var upcomingLimit = DateTime.UtcNow.AddDays(_options.DaysAhead);
                    var allLeagues = (await leagueRepo.GetAllAsync()).ToList();

                    foreach (var league in allLeagues)
                    {
                        if (stoppingToken.IsCancellationRequested) break;

                        var leagueId = league.Id;
                        // Only process current year and next year (if available)
                        var seasons = league.Seasons
                            .Select(s => s.Year)
                            .Where(y => y == currentYear || y == currentYear + 1)
                            .Distinct()
                            .OrderBy(y => y)
                            .ToList();

                        foreach (var season in seasons)
                        {
                            if (stoppingToken.IsCancellationRequested) break;

                            // ── Fixtures & Standings ──
                            if (await tracker.TryMarkStartedAsync("FixturesAndStandings", leagueId, season))
                            {
                                try
                                {
                                    _logger.LogInformation("Fetching Fixtures L={L} S={S}...", leagueId, season);
                                    var fixturesResult = await ApiFootballResilience.TryExecuteAsync(
                                        ct => apiClient.GetFixturesByLeagueAsync(leagueId, season, ct),
                                        _logger, httpOptions, $"GetFixtures L={leagueId} S={season}", stoppingToken);

                                    if (fixturesResult.Success && fixturesResult.Result != null)
                                    {
                                        var changedTeamIds = new HashSet<int>();

                                        // Cache upcoming fixture IDs to avoid re-fetching Predictions/Odds we already have
                                        var upcomingIds = fixturesResult.Result
                                            .Where(f => f.Date > DateTime.UtcNow && f.Date <= upcomingLimit)
                                            .Select(f => f.Id).ToList();
                                        var existingPreds = upcomingIds.Count > 0
                                            ? (await predictionRepo.GetByFixtureIdsAsync(upcomingIds)).ToDictionary(p => p.FixtureId)
                                            : new Dictionary<int, MatchPrediction>();
                                        var existingOdds = upcomingIds.Count > 0
                                            ? (await oddsRepo.GetByFixtureIdsAsync(upcomingIds)).ToDictionary(o => o.FixtureId)
                                            : new Dictionary<int, MatchOdds>();

                                        foreach (var f in fixturesResult.Result)
                                        {
                                            await fixtureRepo.UpsertAsync(f);
                                            changedTeamIds.Add(f.HomeTeamId);
                                            changedTeamIds.Add(f.AwayTeamId);

                                            if (f.Date > DateTime.UtcNow && f.Date <= upcomingLimit)
                                            {
                                                if (!existingPreds.ContainsKey(f.Id))
                                                {
                                                    var predR = await ApiFootballResilience.TryExecuteAsync(
                                                        ct => apiClient.GetPredictionAsync(f.Id, ct),
                                                        _logger, httpOptions, $"GetPrediction F={f.Id}", stoppingToken);
                                                    if (predR.Success && predR.Result != null)
                                                        await predictionRepo.UpsertAsync(predR.Result);
                                                    await Task.Delay(_options.PerFixtureDelayMs, stoppingToken);
                                                }

                                                if (!existingOdds.ContainsKey(f.Id))
                                                {
                                                    var oddsR = await ApiFootballResilience.TryExecuteAsync(
                                                        ct => apiClient.GetOddsAsync(f.Id, ct),
                                                        _logger, httpOptions, $"GetOdds F={f.Id}", stoppingToken);
                                                    if (oddsR.Success && oddsR.Result != null)
                                                        await oddsRepo.UpsertAsync(oddsR.Result);
                                                    await Task.Delay(_options.PerFixtureDelayMs, stoppingToken);
                                                }
                                            }
                                        }

                                        await redisCache.IncrementAsync("v:fixtures:list");
                                        await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
                                        foreach (var tid in changedTeamIds.Where(id => id > 0))
                                            await redisCache.IncrementAsync($"v:team:{tid}");
                                    }

                                    // ── Standings (inline) ──
                                    _logger.LogInformation("Fetching Standings L={L} S={S}...", leagueId, season);
                                    var standingsResult = await ApiFootballResilience.TryExecuteAsync(
                                        ct => apiClient.GetStandingsAsync(leagueId, season, ct),
                                        _logger, httpOptions, $"GetStandings L={leagueId} S={season}", stoppingToken);

                                    if (standingsResult.Success && standingsResult.Result != null)
                                    {
                                        await standingsRepo.UpsertAsync(standingsResult.Result);
                                        await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
                                    }

                                    // Mark as done even if some predictions/odds failed (they're non-critical)
                                    await tracker.MarkDoneAsync("FixturesAndStandings", leagueId, season);
                                }
                                catch (ApiFootballRateLimitException)
                                {
                                    await tracker.MarkFailedAsync("FixturesAndStandings", leagueId, season, "RateLimit");
                                    throw;
                                }
                                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                                {
                                    await tracker.MarkFailedAsync("FixturesAndStandings", leagueId, season, "Canceled");
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    await tracker.MarkFailedAsync("FixturesAndStandings", leagueId, season, ex.Message);
                                    _ = WorkerErrorLogger.LogAsync(errorLogRepo, _logger, "DailyDynamicWorker", "FixturesAndStandings", ex, leagueId, season);
                                }
                            }

                            // ── Top Scorers ──
                            if (await tracker.TryMarkStartedAsync("TopScorers", leagueId, season))
                            {
                                try
                                {
                                    _logger.LogInformation("Fetching TopScorers L={L} S={S}...", leagueId, season);
                                    var tsResult = await ApiFootballResilience.TryExecuteAsync(
                                        ct => apiClient.GetTopScorersAsync(leagueId, season, ct),
                                        _logger, httpOptions, $"GetTopScorers L={leagueId} S={season}", stoppingToken);

                                    if (tsResult.Success)
                                    {
                                        if (tsResult.Result != null && tsResult.Result.Any())
                                        {
                                            await topScorerRepo.UpsertAsync(new TopScorer
                                            {
                                                Id = $"{leagueId}_{season}",
                                                LeagueId = leagueId,
                                                Season = season,
                                                Scorers = tsResult.Result.ToList()
                                            });
                                            await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
                                        }
                                        await tracker.MarkDoneAsync("TopScorers", leagueId, season);
                                    }
                                }
                                catch (ApiFootballRateLimitException)
                                {
                                    await tracker.MarkFailedAsync("TopScorers", leagueId, season, "RateLimit");
                                    throw;
                                }
                                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                                {
                                    await tracker.MarkFailedAsync("TopScorers", leagueId, season, "Canceled");
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    await tracker.MarkFailedAsync("TopScorers", leagueId, season, ex.Message);
                                    _ = WorkerErrorLogger.LogAsync(errorLogRepo, _logger, "DailyDynamicWorker", "TopScorers", ex, leagueId, season);
                                }
                            }

                            await Task.Delay(100, stoppingToken); // Reduce delay
                        }
                    }

                    _logger.LogInformation("DailyDynamicWorker sync completed.");
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "Rate limited until {Until}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rls = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "DailyDynamicWorker", "OuterLoop", ex);
                    await rls.DelayIfBlockedAsync(stoppingToken);
                    cycleHadSkipped = true;
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("DailyDynamicWorker is stopping due to cancellation request.");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "DailyDynamicWorker error.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "DailyDynamicWorker", "OuterLoop", ex);
                    cycleHadSkipped = true;
                }

                await Task.Delay(cycleHadSkipped ? TimeSpan.FromMinutes(5) : _options.Interval, stoppingToken);
            }
        }
    }
}
