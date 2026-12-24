using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MainApp.Workers.Options;
using System.Collections.Generic;

namespace MainApp.Workers.Jobs
{
    public class RealtimeWorker : BackgroundService
    {
        private readonly ILogger<RealtimeWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly RealtimeWorkerOptions _options;

        private static readonly HashSet<string> LiveStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Live", "LIVE", "1H", "2H", "HT", "ET", "BT", "P", "SUSP", "INT"
        };
        private static readonly TimeSpan MaxSaneLiveDuration = TimeSpan.FromHours(4);

        public RealtimeWorker(
            ILogger<RealtimeWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<RealtimeWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("RealtimeWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("RealtimeWorker is disabled via configuration.");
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
                    _logger.LogInformation("Running RealtimeWorker sync at {Time}", DateTimeOffset.Now);

                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                        await rateLimitState.DelayIfBlockedAsync(stoppingToken);

                        var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
                        var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                        var matchDetailsRepo = scope.ServiceProvider.GetRequiredService<IMatchDetailsRepository>();
                        var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
                        var redisConn = scope.ServiceProvider.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>();
                        var liveSetKey = "fixtures:live:ids";
                        var changedTeamIds = new HashSet<int>();
                        var hadFixtureUpdates = false;
                        var shouldIdleBecauseNoLiveFixtures = false;

                        var allowLeagueIds = await ResolveAllowLeagueIdsAsync(scope);

                        // 1. Get Live Fixtures
                        _logger.LogInformation("Fetching Live Fixtures...");
                        var allLiveFixtures = await apiClient.GetLiveFixturesAsync(stoppingToken);

                        // If the API has no live fixtures, still scan the DB to clear stale live statuses before idling.
                        if (allLiveFixtures == null || !allLiveFixtures.Any())
                        {
                            var cachedLiveIds = await LoadCachedLiveIdsAsync(redisCache, liveSetKey);
                            if (cachedLiveIds.Count == 0)
                            {
                                _logger.LogInformation("No live fixtures from API or Redis. Will scan DB for stale live statuses before idling.");
                                shouldIdleBecauseNoLiveFixtures = true;
                                allLiveFixtures = Enumerable.Empty<Fixture>();
                            }
                            else
                            {
                                _logger.LogInformation($"No live fixtures from API, but Redis has {cachedLiveIds.Count} stale entries. Cleaning up...");
                            }
                        }

                        if (allLiveFixtures != null)
                        {
                            var liveFixtures = allLiveFixtures
                                .Where(f => allowLeagueIds.Contains(f.LeagueId))
                                .ToList();

                            var currentLiveFixtureIds = liveFixtures.Select(f => f.Id).ToHashSet();
                            
                            foreach (var fixture in liveFixtures)
                            {
                                // Keep DB in sync while match is live to avoid stale status/score after it leaves Redis live cache.
                                // Only upsert when fixture has changed to avoid busting caches unnecessarily.
                                var fixtureUpdated = await UpsertFixtureIfChangedAsync(fixtureRepo, fixture, stoppingToken);
                                if (fixtureUpdated)
                                {
                                    hadFixtureUpdates = true;
                                    changedTeamIds.Add(fixture.HomeTeamId);
                                    changedTeamIds.Add(fixture.AwayTeamId);
                                    await redisCache.IncrementAsync($"v:fixture:{fixture.Id}");
                                }

                                // 2. Cache live status in Redis for super-fast API reads
                                var cacheKey = $"fixture:live:{fixture.Id}";
                                var fixtureJson = JsonSerializer.Serialize(fixture);
                                await redisCache.SetStringAsync(cacheKey, fixtureJson, TimeSpan.FromMinutes(_options.CacheTtlMinutes));
                                await redisCache.AddToSetAsync(liveSetKey, new[] { fixture.Id.ToString() }, TimeSpan.FromMinutes(_options.CacheTtlMinutes));

                                // 3. Check if match has finished
                                if (fixture.Status == "FT" || fixture.Status == "AET" || fixture.Status == "PEN")
                                {
                                    _logger.LogInformation($"Match {fixture.Id} finished. Updating final statistics.");
                                    
                                    // Short pause to avoid 429 errors when several matches finish at once
                                    await Task.Delay(_options.FinishedMatchDelayMs, stoppingToken);

                                    // Call `/fixtures/statistics`
                                    var details = await apiClient.GetMatchDetailsAsync(fixture.Id, stoppingToken);
                                    if (details != null && HasSubstantialMatchDetails(details))
                                    {
                                        await matchDetailsRepo.UpsertAsync(details);
                                        await redisCache.IncrementAsync($"v:fixture:{fixture.Id}");
                                    }
                                    
                                    // Remove from Redis Live cache
                                    await redisCache.RemoveAsync(cacheKey);
                                    await redisCache.RemoveFromSetAsync(liveSetKey, new[] { fixture.Id.ToString() });
                                }
                            }

                            // 2) Reconcile: fixtures still in Redis but no longer in the live response
                            var cachedLiveIds = await LoadCachedLiveIdsAsync(redisCache, liveSetKey);
                            var missingFromApi = cachedLiveIds.Except(currentLiveFixtureIds).ToList();

                            if (missingFromApi.Count > 0)
                            {
                                // Guard: if the filtered live response is empty but Redis still has live fixtures, avoid a mass finalize.
                                var maxFinalize = Math.Clamp(_options.MaxFinalizePerRun, 1, 200);
                                if (liveFixtures.Count == 0 && cachedLiveIds.Count > 0)
                                {
                                    _logger.LogWarning(
                                        "Live response is empty after allowlist filter while Redis has {RedisCount} live fixtures. " +
                                        "Will process at most {MaxFinalize} missing fixtures this run to avoid false-positive.",
                                        cachedLiveIds.Count,
                                        maxFinalize);
                                    missingFromApi = missingFromApi.Take(maxFinalize).ToList();
                                }

                                foreach (var fixtureId in missingFromApi)
                                {
                                    if (stoppingToken.IsCancellationRequested) break;
                                    await Task.Delay(_options.FinishedMatchDelayMs, stoppingToken); // rate-limit friendly

                                    var latest = await apiClient.GetFixtureByIdAsync(fixtureId, stoppingToken);
                                    if (latest == null) continue;

                                    // If the fixture belongs to a league outside the allowlist => clean Redis (not stored in the system)
                                    if (allowLeagueIds.Count > 0 && !allowLeagueIds.Contains(latest.LeagueId))
                                    {
                                        await redisCache.RemoveAsync($"fixture:live:{fixtureId}");
                                        await redisCache.RemoveFromSetAsync(liveSetKey, new[] { fixtureId.ToString() });
                                        continue;
                                    }

                                    // If still live (missing from the API live list), refresh Redis to self-heal
                                    if (IsLiveStatus(latest.Status))
                                    {
                                        // Sometimes the API-Football fixture is still "2H" while the match details already have full time.
                                        // If the details show full time, treat the match as finished and finalize it.
                                        var finalDetails = await apiClient.GetMatchDetailsAsync(latest.Id, stoppingToken);
                                        var hasFulltime =
                                            finalDetails?.Score?.Fulltime?.Home != null ||
                                            finalDetails?.Score?.Fulltime?.Away != null;

                                        if (finalDetails != null && hasFulltime)
                                        {
                                            // Force the status to FT so it does not stay stuck at 90' in the DB.
                                            latest.Status = "FT";
                                            latest.Elapsed = Math.Max(latest.Elapsed, 90);
                                            if (finalDetails.Score.Fulltime.Home != null) latest.HomeScore = finalDetails.Score.Fulltime.Home;
                                            if (finalDetails.Score.Fulltime.Away != null) latest.AwayScore = finalDetails.Score.Fulltime.Away;

                                            var forcedFixtureUpdated = await UpsertFixtureIfChangedAsync(fixtureRepo, latest, stoppingToken);
                                            if (forcedFixtureUpdated)
                                            {
                                                hadFixtureUpdates = true;
                                                changedTeamIds.Add(latest.HomeTeamId);
                                                changedTeamIds.Add(latest.AwayTeamId);
                                                await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                            }

                                            if (HasSubstantialMatchDetails(finalDetails))
                                            {
                                                await matchDetailsRepo.UpsertAsync(finalDetails);
                                                hadFixtureUpdates = true;
                                                await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                            }

                                            await redisCache.RemoveAsync($"fixture:live:{latest.Id}");
                                            await redisCache.RemoveFromSetAsync(liveSetKey, new[] { latest.Id.ToString() });
                                            continue;
                                        }

                                        // Without full time, assume the API live list is temporarily incomplete -> self-heal redis.
                                        var cacheKey = $"fixture:live:{latest.Id}";
                                        await redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(latest), TimeSpan.FromMinutes(_options.CacheTtlMinutes));
                                        await redisCache.AddToSetAsync(liveSetKey, new[] { latest.Id.ToString() }, TimeSpan.FromMinutes(_options.CacheTtlMinutes));
                                        continue;
                                    }

                                    // No longer live => update DB + fetch details + remove from Redis
                                    var fixtureUpdated = await UpsertFixtureIfChangedAsync(fixtureRepo, latest, stoppingToken);
                                    if (fixtureUpdated)
                                    {
                                        hadFixtureUpdates = true;
                                        changedTeamIds.Add(latest.HomeTeamId);
                                        changedTeamIds.Add(latest.AwayTeamId);
                                        await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                    }

                                    var finalDetails2 = await apiClient.GetMatchDetailsAsync(latest.Id, stoppingToken);
                                    if (finalDetails2 != null && HasSubstantialMatchDetails(finalDetails2))
                                    {
                                        await matchDetailsRepo.UpsertAsync(finalDetails2);
                                        hadFixtureUpdates = true;
                                        await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                    }

                                    await redisCache.RemoveAsync($"fixture:live:{latest.Id}");
                                    await redisCache.RemoveFromSetAsync(liveSetKey, new[] { latest.Id.ToString() });
                                }
                            }

                            var staleDbLive = (await fixtureRepo.GetByDateRangeAsync(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow))
                                .Where(f => IsLiveStatus(f.Status))
                                .Where(f => f.Date != DateTime.MinValue && f.Date <= DateTime.UtcNow - MaxSaneLiveDuration)
                                .Where(f => !currentLiveFixtureIds.Contains(f.Id))
                                .Where(f => allowLeagueIds.Count == 0 || allowLeagueIds.Contains(f.LeagueId))
                                .ToList();

                            if (staleDbLive.Count > 0)
                            {
                                _logger.LogWarning(
                                    "Found {Count} stale live fixtures in DB older than {MaxLiveHours}h. Reconciling with fixture endpoint...",
                                    staleDbLive.Count,
                                    MaxSaneLiveDuration.TotalHours);

                                foreach (var fixture in staleDbLive)
                                {
                                    if (stoppingToken.IsCancellationRequested) break;
                                    await Task.Delay(_options.FinishedMatchDelayMs, stoppingToken);

                                    var latest = await apiClient.GetFixtureByIdAsync(fixture.Id, stoppingToken);
                                    if (latest == null) continue;

                                    if (IsLiveStatus(latest.Status))
                                    {
                                        await redisCache.SetStringAsync($"fixture:live:{latest.Id}", JsonSerializer.Serialize(latest), TimeSpan.FromMinutes(_options.CacheTtlMinutes));
                                        await redisCache.AddToSetAsync(liveSetKey, new[] { latest.Id.ToString() }, TimeSpan.FromMinutes(_options.CacheTtlMinutes));

                                        var refreshed = await UpsertFixtureIfChangedAsync(fixtureRepo, latest, stoppingToken);
                                        if (refreshed)
                                        {
                                            hadFixtureUpdates = true;
                                            changedTeamIds.Add(latest.HomeTeamId);
                                            changedTeamIds.Add(latest.AwayTeamId);
                                            await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                        }

                                        continue;
                                    }

                                    var finalized = await UpsertFixtureIfChangedAsync(fixtureRepo, latest, stoppingToken);
                                    if (finalized)
                                    {
                                        hadFixtureUpdates = true;
                                        changedTeamIds.Add(latest.HomeTeamId);
                                        changedTeamIds.Add(latest.AwayTeamId);
                                        await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                    }

                                    var finalDetails = await apiClient.GetMatchDetailsAsync(latest.Id, stoppingToken);
                                    if (finalDetails != null && HasSubstantialMatchDetails(finalDetails))
                                    {
                                        await matchDetailsRepo.UpsertAsync(finalDetails);
                                        hadFixtureUpdates = true;
                                        await redisCache.IncrementAsync($"v:fixture:{latest.Id}");
                                    }

                                    await redisCache.RemoveAsync($"fixture:live:{latest.Id}");
                                    await redisCache.RemoveFromSetAsync(liveSetKey, new[] { latest.Id.ToString() });
                                }
                            }
                        }
                        else
                        {
                            // Guard: API live call failed -> do not reconcile by diff, to avoid finalizing by mistake.
                            _logger.LogWarning("GetLiveFixturesAsync returned null. Skipping Redis reconcile for this run.");
                        }

                        // Invalidate list caches if any fixture changed (especially important for past dates where TTL is long).
                        if (hadFixtureUpdates)
                        {
                            await redisCache.IncrementAsync("v:fixtures:list");
                            foreach (var teamId in changedTeamIds)
                            {
                                if (teamId > 0)
                                {
                                    await redisCache.IncrementAsync($"v:team:{teamId}");
                                }
                            }
                        }
                        
                        _logger.LogInformation("Publishing update to Redis channel 'live_fixtures_channel'...");
                        var subscriber = redisConn.GetSubscriber();
                        await subscriber.PublishAsync(StackExchange.Redis.RedisChannel.Literal("live_fixtures_channel"), "updated");
                        
                        _logger.LogInformation("RealtimeWorker sync completed.");

                        if (shouldIdleBecauseNoLiveFixtures)
                        {
                            _logger.LogInformation("RealtimeWorker entering idle mode for 15 minutes.");
                            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
                            continue;
                        }
                    }
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "API-Football rate limited until {BlockedUntilUtc}. RealtimeWorker waiting for quota reset.", ex.BlockedUntilUtc);
                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                        var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                        _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "RealtimeWorker", "OuterLoop", ex);
                        await rateLimitState.DelayIfBlockedAsync(stoppingToken);
                    }
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("RealtimeWorker is stopping due to cancellation request.");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred executing RealtimeWorker.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "RealtimeWorker", "OuterLoop", ex);
                }

                // Run every 1 minute
                await Task.Delay(_options.Interval, stoppingToken);
            }
        }

        private static async Task<bool> UpsertFixtureIfChangedAsync(IFixtureRepository fixtureRepo, Fixture incoming, CancellationToken cancellationToken)
        {
            // Avoid unnecessary writes and cache busting: only upsert when key fields differ.
            var existing = await fixtureRepo.GetByIdAsync(incoming.Id);
            if (existing == null)
            {
                await fixtureRepo.UpsertAsync(incoming);
                return true;
            }

            var changed =
                !string.Equals(existing.Status, incoming.Status, StringComparison.Ordinal) ||
                existing.Elapsed != incoming.Elapsed ||
                existing.HomeScore != incoming.HomeScore ||
                existing.AwayScore != incoming.AwayScore ||
                existing.Date != incoming.Date ||
                existing.LeagueId != incoming.LeagueId ||
                existing.Season != incoming.Season ||
                existing.HomeTeamId != incoming.HomeTeamId ||
                existing.AwayTeamId != incoming.AwayTeamId;

            if (!changed) return false;

            await fixtureRepo.UpsertAsync(incoming);
            return true;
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

        private async Task<HashSet<int>> ResolveAllowLeagueIdsAsync(IServiceScope scope)
        {
            // Respect LeagueAllowlist when it is configured
            if (_options.LeagueAllowlist != null && _options.LeagueAllowlist.Count > 0)
            {
                return _options.LeagueAllowlist.Where(x => x > 0).ToHashSet();
            }

            // Cache readyLeagueIds in Redis for 30s to avoid querying MongoDB constantly
            var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
            var cacheKey = "meta:ready_league_ids";
            var cached = await redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                return JsonSerializer.Deserialize<HashSet<int>>(cached) ?? new HashSet<int>();
            }

            var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
            var ids = await lsRepo.GetReadyLeagueIdsAsync();
            await redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(ids), TimeSpan.FromSeconds(30));
            return ids;
        }

        private static bool IsLiveStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return false;
            return LiveStatuses.Contains(status.Trim());
        }

        private static async Task<HashSet<int>> LoadCachedLiveIdsAsync(IRedisCacheService redisCache, string liveSetKey)
        {
            var ids = new HashSet<int>();
            var members = (await redisCache.GetSetMembersAsync(liveSetKey)).ToList();

            if (members.Count == 0)
            {
                // fallback scan keys: fixture:live:*
                var keys = (await redisCache.GetKeysByPatternAsync("fixture:live:*")).ToList();
                foreach (var k in keys)
                {
                    var parts = k.Split(':');
                    if (parts.Length < 3) continue;
                    if (int.TryParse(parts[^1], out var id) && id > 0)
                    {
                        ids.Add(id);
                    }
                }

                return ids;
            }

            // parse members -> ids list
            var parsed = new List<int>(members.Count);
            foreach (var m in members)
            {
                if (int.TryParse(m, out var id) && id > 0)
                {
                    parsed.Add(id);
                    ids.Add(id);
                }
            }

            // cleanup: remove ids that don't have fixture:live:{id} key anymore
            var keysToCheck = parsed.Select(id => $"fixture:live:{id}").ToList();
            var kvs = await redisCache.GetStringsAsync(keysToCheck);
            var missingMembers = new List<string>();

            foreach (var id in parsed)
            {
                if (!kvs.TryGetValue($"fixture:live:{id}", out var json) || string.IsNullOrWhiteSpace(json))
                {
                    missingMembers.Add(id.ToString());
                    ids.Remove(id);
                }
            }

            if (missingMembers.Count > 0)
            {
                await redisCache.RemoveFromSetAsync(liveSetKey, missingMembers);
            }

            return ids;
        }
    }
}
