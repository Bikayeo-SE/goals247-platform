using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
    public class HistoricalBackfillWorker : BackgroundService
    {
        private readonly ILogger<HistoricalBackfillWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly HistoricalBackfillWorkerOptions _options;

        public HistoricalBackfillWorker(
            ILogger<HistoricalBackfillWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<HistoricalBackfillWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("HistoricalBackfillWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("HistoricalBackfillWorker is disabled.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.StartupDelay, stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var hadSkipped = false;

                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    await rateLimitState.DelayIfBlockedAsync(stoppingToken);

                    var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
                    var httpOptions = scope.ServiceProvider.GetRequiredService<IOptions<ApiFootballHttpClientOptions>>().Value;
                    var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                    var matchDetailsRepo = scope.ServiceProvider.GetRequiredService<IMatchDetailsRepository>();
                    var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
                    var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>();
                    var errorLogRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    var tracker = new SyncTracker(syncRepo, _logger);

                    var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();

                    var currentYear = DateTime.UtcNow.Year;
                    var allLeagues = (await leagueRepo.GetAllAsync()).ToList();

                    foreach (var league in allLeagues)
                    {
                        if (stoppingToken.IsCancellationRequested) break;

                        var leagueId = league.Id;
                        var seasons = league.Seasons
                            .Select(s => s.Year)
                            .Where(y => y > 0 && y < currentYear)
                            .Distinct()
                            .OrderBy(y => y)
                            .ToList();

                        foreach (var season in seasons)
                        {
                            if (stoppingToken.IsCancellationRequested) break;

                            if (!await tracker.TryMarkStartedAsync("MatchDetails", leagueId, season))
                                continue; // already done

                            try
                            {
                                _logger.LogInformation("Backfilling MatchDetails L={L} S={S}...", leagueId, season);
                                var seasonStartUtc = DateTime.UtcNow;
                                var allOk = true;

                                var missingCacheKey = $"backfill:missing:{leagueId}:{season}";
                                var cachedMissingJson = await redisCache.GetStringAsync(missingCacheKey);
                                List<int>? missing = null;

                                if (!string.IsNullOrEmpty(cachedMissingJson))
                                {
                                    missing = JsonSerializer.Deserialize<List<int>>(cachedMissingJson);
                                    _logger.LogInformation("Loaded {Count} missing fixture IDs from Redis cache L={L} S={S}", missing!.Count, leagueId, season);
                                }
                                else
                                {
                                    try
                                    {
                                        var fixturesResult = await ApiFootballResilience.TryExecuteAsync(
                                            ct => apiClient.GetFixturesByLeagueAsync(leagueId, season, ct),
                                            _logger, httpOptions, $"GetFixtures L={leagueId} S={season}", stoppingToken);

                                        if (fixturesResult.Success && fixturesResult.Result != null)
                                        {
                                            var finishedIds = fixturesResult.Result
                                                .Where(f => f.Status is "FT" or "AET" or "PEN")
                                                .Select(f => f.Id).Distinct().ToList();

                                            var existing = await matchDetailsRepo.GetByFixtureIdsAsync(finishedIds);
                                            var existingSubstantial = existing
                                                .Where(HasSubstantialMatchDetails)
                                                .Select(x => x.FixtureId).ToHashSet();

                                            missing = finishedIds.Where(id => !existingSubstantial.Contains(id)).ToList();
                                            await redisCache.SetStringAsync(missingCacheKey, JsonSerializer.Serialize(missing), TimeSpan.FromDays(7));
                                        }
                                    }
                                    catch (ApiFootballRateLimitException)
                                    {
                                        await tracker.MarkFailedAsync("MatchDetails", leagueId, season, "RateLimit at GetFixtures");
                                        throw;
                                    }
                                }

                                if (missing != null && missing.Count > 0)
                                {
                                    const int batchSize = 20; // Increase batch size to use more API calls
                                    while (missing.Count > 0)
                                    {
                                        if (stoppingToken.IsCancellationRequested) break;

                                        if (DateTime.UtcNow - seasonStartUtc >= _options.MatchDetailsSeasonRetryBudget)
                                        {
                                            allOk = false;
                                            _logger.LogWarning("Season retry budget exceeded L={L} S={S}. Remaining: {Count}", leagueId, season, missing.Count);
                                            break;
                                        }

                                        var batch = missing.Take(batchSize).ToList();
                                        missing.RemoveRange(0, Math.Min(batchSize, missing.Count));

                                        try
                                        {
                                            var tasks = batch.Select(async fixtureId =>
                                            {
                                                var r = await ApiFootballResilience.TryExecuteAsync(
                                                    ct => apiClient.GetMatchDetailsAsync(fixtureId, ct),
                                                    _logger, httpOptions, $"GetMatchDetails F={fixtureId}", stoppingToken, _options.MatchDetailsSeasonRetryBudget);
                                                return (fixtureId, r);
                                            });

                                            var batchResults = await Task.WhenAll(tasks);

                                            foreach (var (fixtureId, detailsResult) in batchResults)
                                            {
                                                if (detailsResult.Success && detailsResult.Result != null && HasSubstantialMatchDetails(detailsResult.Result))
                                                {
                                                    await matchDetailsRepo.UpsertAsync(detailsResult.Result);
                                                    await redisCache.IncrementAsync($"v:fixture:{fixtureId}");
                                                }
                                                else
                                                {
                                                    allOk = false;
                                                    if (!missing.Contains(fixtureId)) missing.Add(fixtureId);
                                                }
                                            }
                                        }
                                        catch (ApiFootballRateLimitException)
                                        {
                                            _logger.LogWarning("Rate limited during batch L={L} S={S}. Saving {Count} remaining IDs.", leagueId, season, missing.Count);
                                            await redisCache.SetStringAsync(missingCacheKey, JsonSerializer.Serialize(missing), TimeSpan.FromDays(7));
                                            throw;
                                        }

                                        await Task.Delay(100, stoppingToken); // Reduce delay between batches
                                    }

                                    if (missing.Count > 0)
                                        await redisCache.SetStringAsync(missingCacheKey, JsonSerializer.Serialize(missing), TimeSpan.FromDays(7));
                                    else
                                        await redisCache.RemoveAsync(missingCacheKey);
                                }
                                else if (missing is { Count: 0 })
                                {
                                    await redisCache.RemoveAsync(missingCacheKey);
                                }

                                if (allOk && missing is { Count: 0 } or null)
                                    await tracker.MarkDoneAsync("MatchDetails", leagueId, season);
                                else
                                    hadSkipped = true;
                            }
                            catch (ApiFootballRateLimitException)
                            {
                                await tracker.MarkFailedAsync("MatchDetails", leagueId, season, "RateLimit");
                                throw;
                            }
                            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                            catch (Exception ex)
                            {
                                await tracker.MarkFailedAsync("MatchDetails", leagueId, season, ex.Message);
                                _ = WorkerErrorLogger.LogAsync(errorLogRepo, _logger, "HistoricalBackfillWorker", "MatchDetails", ex, leagueId, season);
                                hadSkipped = true;
                            }
                        }
                    }

                    _logger.LogInformation("HistoricalBackfillWorker sync completed.");
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "Rate limited until {Until}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rls = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "HistoricalBackfillWorker", "OuterLoop", ex);
                    await rls.DelayIfBlockedAsync(stoppingToken);
                    hadSkipped = true;
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("HistoricalBackfillWorker is stopping due to cancellation request.");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "HistoricalBackfillWorker error.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "HistoricalBackfillWorker", "OuterLoop", ex);
                    hadSkipped = true;
                }

                await Task.Delay(hadSkipped ? TimeSpan.FromMinutes(5) : _options.Interval, stoppingToken);
            }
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
    }
}
