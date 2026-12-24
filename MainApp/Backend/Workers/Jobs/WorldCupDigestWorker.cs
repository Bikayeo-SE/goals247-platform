using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using MainApp.Domain.Entities;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public sealed class WorldCupDigestWorker : BackgroundService
    {
        private readonly ILogger<WorldCupDigestWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly WorldCupDigestWorkerOptions _options;
        private readonly WorldCupOptions _worldCupOptions;

        public WorldCupDigestWorker(
            ILogger<WorldCupDigestWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<WorldCupDigestWorkerOptions> options,
            IOptions<WorldCupOptions> worldCupOptions)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
            _worldCupOptions = worldCupOptions.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("WorldCupDigestWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("WorldCupDigestWorker is disabled via configuration.");
                return;
            }

            if (!_worldCupOptions.FeatureFlags.Digest)
            {
                _logger.LogInformation("WorldCup digest feature flag is disabled. Worker will not run.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.StartupDelay, stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var hasLiveMatch = false;
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    await rateLimitState.DelayIfBlockedAsync(stoppingToken);

                    var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
                    var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                    var teamRepo = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
                    var standingsRepo = scope.ServiceProvider.GetRequiredService<IStandingRepository>();
                    var topScorerRepo = scope.ServiceProvider.GetRequiredService<ITopScorerRepository>();
                    var digestRepo = scope.ServiceProvider.GetRequiredService<IWorldCupDigestItemRepository>();
                    var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>();
                    var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();

                    var leagueId = _worldCupOptions.LeagueId;
                    var season = _worldCupOptions.Season;
                    var nowUtc = DateTime.UtcNow;

                    var liveFixturesRaw = await apiClient.GetLiveFixturesAsync(stoppingToken);
                    var liveFixtures = liveFixturesRaw != null 
                        ? liveFixturesRaw.Where(f => f.LeagueId == leagueId && f.Season == season).ToList()
                        : new List<Fixture>();

                    hasLiveMatch = liveFixtures.Any();

                    if (hasLiveMatch)
                    {
                        await BuildFromLiveFixturesAsync(apiClient, fixtureRepo, teamRepo, digestRepo, redisCache, leagueId, season, liveFixtures, stoppingToken);
                    }
                    else
                    {
                        await BuildFromRecentFixturesAsync(apiClient, fixtureRepo, teamRepo, digestRepo, leagueId, season, nowUtc, stoppingToken);
                    }

                    await BuildStandingsDigestIfDueAsync(apiClient, standingsRepo, teamRepo, digestRepo, syncRepo, redisCache, leagueId, season, nowUtc, stoppingToken);
                    await BuildTopScorersDigestIfDueAsync(apiClient, topScorerRepo, digestRepo, syncRepo, redisCache, leagueId, season, nowUtc, stoppingToken);
                    await BuildInjuriesDigestIfDueAsync(apiClient, teamRepo, digestRepo, syncRepo, leagueId, season, nowUtc, stoppingToken);
                    await CleanupRetentionIfDueAsync(digestRepo, syncRepo, leagueId, season, nowUtc);
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "API-Football rate limited until {BlockedUntilUtc}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "WorldCupDigestWorker", "OuterLoop", ex);
                    await rateLimitState.DelayIfBlockedAsync(stoppingToken);
                    continue;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred executing WorldCupDigestWorker.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "WorldCupDigestWorker", "OuterLoop", ex);
                }

                var delay = hasLiveMatch ? _options.LiveInterval : _options.IdleInterval;
                await Task.Delay(delay, stoppingToken);
            }
        }

        private async Task BuildFromLiveFixturesAsync(
            IApiFootballClient apiClient,
            IFixtureRepository fixtureRepo,
            ITeamRepository teamRepo,
            IWorldCupDigestItemRepository digestRepo,
            IRedisCacheService redisCache,
            int leagueId,
            int season,
            List<Fixture> liveFixtures,
            CancellationToken stoppingToken)
        {
            var changedTeamIds = new HashSet<int>();
            foreach (var fixture in liveFixtures)
            {
                await fixtureRepo.UpsertAsync(fixture);
                await redisCache.IncrementAsync("v:fixtures:list");
                await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
                changedTeamIds.Add(fixture.HomeTeamId);
                changedTeamIds.Add(fixture.AwayTeamId);
                await EnsureStatusDigestAsync(digestRepo, teamRepo, fixture, leagueId, season, DateTime.UtcNow);
                await EnsureEventDigestsAsync(apiClient, digestRepo, teamRepo, fixture, leagueId, season, stoppingToken);
                await Task.Delay(_options.PerFixtureDelayMs, stoppingToken);
            }

            foreach (var teamId in changedTeamIds)
            {
                if (teamId > 0)
                {
                    await redisCache.IncrementAsync($"v:team:{teamId}");
                }
            }
        }

        private async Task BuildFromRecentFixturesAsync(
            IApiFootballClient apiClient,
            IFixtureRepository fixtureRepo,
            ITeamRepository teamRepo,
            IWorldCupDigestItemRepository digestRepo,
            int leagueId,
            int season,
            DateTime nowUtc,
            CancellationToken stoppingToken)
        {
            var start = nowUtc.Date.AddDays(-2);
            var end = nowUtc.Date.AddDays(1).AddTicks(-1);

            var fixtures = (await fixtureRepo.GetByDateRangeAsync(start, end))
                .Where(f => f.LeagueId == leagueId && f.Season == season)
                .OrderByDescending(f => f.Date)
                .ToList();

            foreach (var fixture in fixtures)
            {
                await EnsureStatusDigestAsync(digestRepo, teamRepo, fixture, leagueId, season, nowUtc);

                if (IsFinishedStatus(fixture.Status))
                {
                    await EnsureEventDigestsAsync(apiClient, digestRepo, teamRepo, fixture, leagueId, season, stoppingToken);
                    await Task.Delay(_options.PerFixtureDelayMs, stoppingToken);
                }
            }
        }

        private async Task EnsureStatusDigestAsync(
            IWorldCupDigestItemRepository digestRepo,
            ITeamRepository teamRepo,
            Fixture fixture,
            int leagueId,
            int season,
            DateTime nowUtc)
        {
            var homeTeam = await SafeGetTeamNameAsync(teamRepo, fixture.HomeTeamId);
            var awayTeam = await SafeGetTeamNameAsync(teamRepo, fixture.AwayTeamId);

            if (IsLiveStatus(fixture.Status))
            {
                var id = $"wc:{leagueId}:{season}:status:started:{fixture.Id}";
                var existing = await digestRepo.GetByIdAsync(id);
                if (existing == null)
                {
                    var item = new WorldCupDigestItem
                    {
                        Id = id,
                        LeagueId = leagueId,
                        Season = season,
                        Type = "Status",
                        Title = "Kick-off",
                        Summary = $"{homeTeam} vs {awayTeam} has started.",
                        EventTime = fixture.Date,
                        FixtureId = fixture.Id,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc
                    };

                    await digestRepo.UpsertAsync(item);
                }
            }

            if (fixture.Status == "HT")
            {
                var id = $"wc:{leagueId}:{season}:status:ht:{fixture.Id}";
                var existing = await digestRepo.GetByIdAsync(id);
                if (existing == null)
                {
                    var item = new WorldCupDigestItem
                    {
                        Id = id,
                        LeagueId = leagueId,
                        Season = season,
                        Type = "Status",
                        Title = "Half time",
                        Summary = $"{homeTeam} {fixture.HomeScore ?? 0}-{fixture.AwayScore ?? 0} {awayTeam}",
                        EventTime = fixture.Date.AddMinutes(45),
                        FixtureId = fixture.Id,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc
                    };

                    await digestRepo.UpsertAsync(item);
                }
            }

            if (IsFinishedStatus(fixture.Status))
            {
                var id = $"wc:{leagueId}:{season}:status:ft:{fixture.Id}";
                var existing = await digestRepo.GetByIdAsync(id);
                if (existing == null)
                {
                    var ftMinutes = fixture.Status is "AET" or "PEN" ? 120 : 90;
                    var item = new WorldCupDigestItem
                    {
                        Id = id,
                        LeagueId = leagueId,
                        Season = season,
                        Type = "Status",
                        Title = "Full time",
                        Summary = $"{homeTeam} {fixture.HomeScore ?? 0}-{fixture.AwayScore ?? 0} {awayTeam}",
                        EventTime = fixture.Date.AddMinutes(ftMinutes),
                        FixtureId = fixture.Id,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc
                    };

                    await digestRepo.UpsertAsync(item);
                }
            }
        }

        private async Task EnsureEventDigestsAsync(
            IApiFootballClient apiClient,
            IWorldCupDigestItemRepository digestRepo,
            ITeamRepository teamRepo,
            Fixture fixture,
            int leagueId,
            int season,
            CancellationToken stoppingToken)
        {
            MatchDetails? details = null;
            try
            {
                details = await apiClient.GetMatchDetailsAsync(fixture.Id, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to fetch match details for fixture {FixtureId}", fixture.Id);
            }

            if (details == null || details.Events == null || details.Events.Count == 0) return;

            var homeTeam = await SafeGetTeamNameAsync(teamRepo, fixture.HomeTeamId);
            var awayTeam = await SafeGetTeamNameAsync(teamRepo, fixture.AwayTeamId);

            foreach (var ev in details.Events)
            {
                if (!IsDigestRelevantEvent(ev)) continue;

                var eventTime = ApproxEventTimeUtc(fixture.Date, ev.Time, ev.ExtraTime);
                var evKey = $"{fixture.Id}:{ev.Time}:{ev.ExtraTime}:{ev.TeamId}:{ev.PlayerId}:{ev.AssistId}:{ev.Type}:{ev.Detail}";
                var id = $"wc:{leagueId}:{season}:event:{Sha256Hex(evKey)}";
                var teamName = await SafeGetTeamNameAsync(teamRepo, ev.TeamId);

                var (title, summary, type, teamId, playerId) = BuildEventText(ev, teamName, homeTeam, awayTeam, fixture.HomeScore, fixture.AwayScore);

                var item = new WorldCupDigestItem
                {
                    Id = id,
                    LeagueId = leagueId,
                    Season = season,
                    Type = type,
                    Title = title,
                    Summary = summary,
                    EventTime = eventTime,
                    FixtureId = fixture.Id,
                    TeamId = teamId,
                    PlayerId = playerId
                };

                await UpsertIfChangedAsync(digestRepo, item);
                await Task.Delay(10, stoppingToken);
            }
        }

        private async Task BuildStandingsDigestIfDueAsync(
            IApiFootballClient apiClient,
            IStandingRepository standingsRepo,
            ITeamRepository teamRepo,
            IWorldCupDigestItemRepository digestRepo,
            ISyncTrackingRepository syncRepo,
            IRedisCacheService redisCache,
            int leagueId,
            int season,
            DateTime nowUtc,
            CancellationToken stoppingToken)
        {
            var tracking = await syncRepo.GetAsync("WorldCupDigestStandings", leagueId, season);
            if (tracking != null && nowUtc - tracking.LastSyncAt < _options.StandingsInterval) return;

            var latest = await apiClient.GetStandingsAsync(leagueId, season, stoppingToken);
            if (latest == null) return;

            var existing = await standingsRepo.GetByLeagueAndSeasonAsync(leagueId, season);
            var existingHash = existing == null ? "" : Sha256Hex(SerializeStandings(existing));
            var latestHash = Sha256Hex(SerializeStandings(latest));

            if (!string.Equals(existingHash, latestHash, StringComparison.Ordinal))
            {
                var id = $"wc:{leagueId}:{season}:standings:{latestHash}";
                var summary = await BuildStandingsSummaryAsync(teamRepo, latest);
                var item = new WorldCupDigestItem
                {
                    Id = id,
                    LeagueId = leagueId,
                    Season = season,
                    Type = "Standings",
                    Title = "Standings updated",
                    Summary = summary,
                    EventTime = nowUtc
                };

                await UpsertIfChangedAsync(digestRepo, item);
            }

            await standingsRepo.UpsertAsync(latest);
            await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
            await syncRepo.UpsertAsync(new SyncTracking
            {
                DataType = "WorldCupDigestStandings",
                LeagueId = leagueId,
                Season = season,
                LastSyncAt = nowUtc,
                IsCompleted = false
            });
        }

        private async Task BuildTopScorersDigestIfDueAsync(
            IApiFootballClient apiClient,
            ITopScorerRepository topScorerRepo,
            IWorldCupDigestItemRepository digestRepo,
            ISyncTrackingRepository syncRepo,
            IRedisCacheService redisCache,
            int leagueId,
            int season,
            DateTime nowUtc,
            CancellationToken stoppingToken)
        {
            var tracking = await syncRepo.GetAsync("WorldCupDigestTopScorers", leagueId, season);
            if (tracking != null && nowUtc - tracking.LastSyncAt < _options.TopScorersInterval) return;

            var latestScorers = (await apiClient.GetTopScorersAsync(leagueId, season, stoppingToken)).ToList();
            if (!latestScorers.Any()) return;

            var existing = await topScorerRepo.GetByLeagueAndSeasonAsync(leagueId, season);
            var existingHash = existing == null ? "" : Sha256Hex(SerializeTopScorers(existing.Scorers));
            var latestHash = Sha256Hex(SerializeTopScorers(latestScorers));

            if (!string.Equals(existingHash, latestHash, StringComparison.Ordinal))
            {
                var id = $"wc:{leagueId}:{season}:topscorers:{latestHash}";
                var summary = BuildTopScorersSummary(latestScorers);
                var item = new WorldCupDigestItem
                {
                    Id = id,
                    LeagueId = leagueId,
                    Season = season,
                    Type = "TopScorers",
                    Title = "Top scorers updated",
                    Summary = summary,
                    EventTime = nowUtc
                };

                await UpsertIfChangedAsync(digestRepo, item);
            }

            await topScorerRepo.UpsertAsync(new TopScorer
            {
                Id = $"{leagueId}_{season}",
                LeagueId = leagueId,
                Season = season,
                Scorers = latestScorers
            });
            await redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");

            await syncRepo.UpsertAsync(new SyncTracking
            {
                DataType = "WorldCupDigestTopScorers",
                LeagueId = leagueId,
                Season = season,
                LastSyncAt = nowUtc,
                IsCompleted = false
            });
        }

        private async Task BuildInjuriesDigestIfDueAsync(
            IApiFootballClient apiClient,
            ITeamRepository teamRepo,
            IWorldCupDigestItemRepository digestRepo,
            ISyncTrackingRepository syncRepo,
            int leagueId,
            int season,
            DateTime nowUtc,
            CancellationToken stoppingToken)
        {
            var tracking = await syncRepo.GetAsync("WorldCupDigestInjuries", leagueId, season);
            if (tracking != null && nowUtc - tracking.LastSyncAt < _options.InjuriesInterval) return;

            var lookbackDays = Math.Clamp(_options.InjuriesLookbackDays, 1, 14);
            for (var d = 0; d < lookbackDays; d++)
            {
                var date = nowUtc.Date.AddDays(-d);
                IEnumerable<InjuryReport> injuries;
                try
                {
                    injuries = await apiClient.GetInjuriesByLeagueAsync(leagueId, season, date, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to fetch injuries for {Date}", date);
                    continue;
                }

                foreach (var injury in injuries)
                {
                    var injuryKey = $"{injury.PlayerId}:{injury.TeamId}:{injury.FixtureId}:{injury.FixtureDate:O}:{injury.Type}:{injury.Reason}";
                    var id = $"wc:{leagueId}:{season}:injury:{Sha256Hex(injuryKey)}";
                    var teamName = string.IsNullOrWhiteSpace(injury.TeamName) ? await SafeGetTeamNameAsync(teamRepo, injury.TeamId) : injury.TeamName;
                    var title = "Injury update";
                    var summary = $"{injury.PlayerName} ({teamName}) • {injury.Type}{(string.IsNullOrWhiteSpace(injury.Reason) ? "" : $": {injury.Reason}")}";

                    var item = new WorldCupDigestItem
                    {
                        Id = id,
                        LeagueId = leagueId,
                        Season = season,
                        Type = "Injury",
                        Title = title,
                        Summary = summary,
                        EventTime = injury.FixtureDate ?? nowUtc,
                        FixtureId = injury.FixtureId,
                        TeamId = injury.TeamId,
                        PlayerId = injury.PlayerId
                    };

                    await UpsertIfChangedAsync(digestRepo, item);
                }
            }

            await syncRepo.UpsertAsync(new SyncTracking
            {
                DataType = "WorldCupDigestInjuries",
                LeagueId = leagueId,
                Season = season,
                LastSyncAt = nowUtc,
                IsCompleted = false
            });
        }

        private async Task CleanupRetentionIfDueAsync(
            IWorldCupDigestItemRepository digestRepo,
            ISyncTrackingRepository syncRepo,
            int leagueId,
            int season,
            DateTime nowUtc)
        {
            var tracking = await syncRepo.GetAsync("WorldCupDigestRetentionCleanup", leagueId, season);
            if (tracking != null && nowUtc - tracking.LastSyncAt < _options.RetentionCleanupInterval) return;

            var retentionDays = Math.Clamp(_worldCupOptions.DataPolicy.DigestRetentionDays, 7, 365);
            var cutoff = nowUtc.AddDays(-retentionDays);
            var deleted = await digestRepo.DeleteOlderThanAsync(leagueId, season, cutoff);

            if (deleted > 0)
            {
                _logger.LogInformation("Deleted {DeletedCount} WorldCupDigestItem older than {Cutoff}", deleted, cutoff);
            }

            await syncRepo.UpsertAsync(new SyncTracking
            {
                DataType = "WorldCupDigestRetentionCleanup",
                LeagueId = leagueId,
                Season = season,
                LastSyncAt = nowUtc,
                IsCompleted = false
            });
        }

        private static bool IsLiveStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return false;
            return status is "1H" or "2H" or "ET" or "BT" or "LIVE";
        }

        private static bool IsFinishedStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return false;
            return status is "FT" or "AET" or "PEN";
        }

        private static bool IsDigestRelevantEvent(MatchEvent ev)
        {
            if (ev == null) return false;
            if (string.Equals(ev.Type, "Goal", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(ev.Type, "Card", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static DateTime ApproxEventTimeUtc(DateTime fixtureDateUtc, int elapsedMinutes, int? extraMinutes)
        {
            var minutes = elapsedMinutes + (extraMinutes ?? 0);
            return fixtureDateUtc.AddMinutes(minutes);
        }

        private static (string Title, string Summary, string Type, int? TeamId, int? PlayerId) BuildEventText(
            MatchEvent ev,
            string teamName,
            string homeTeam,
            string awayTeam,
            int? homeScore,
            int? awayScore)
        {
            if (string.Equals(ev.Type, "Goal", StringComparison.OrdinalIgnoreCase))
            {
                var assistSuffix = string.IsNullOrWhiteSpace(ev.AssistName) ? "" : $" (assist: {ev.AssistName})";
                var title = $"Goal! {ev.PlayerName}";
                var summary = $"{teamName} • {homeTeam} {homeScore ?? 0}-{awayScore ?? 0} {awayTeam} • {ev.Time}'{assistSuffix}";
                return (title, summary, "Goal", ev.TeamId, ev.PlayerId);
            }

            var cardTitle = $"Card: {ev.Detail}";
            var cardSummary = $"{teamName} • {ev.PlayerName} • {ev.Time}'";
            return (cardTitle, cardSummary, "Card", ev.TeamId, ev.PlayerId);
        }

        private static string SerializeStandings(Standing standing)
        {
            var parts = standing.Rankings
                .OrderBy(r => r.Group)
                .ThenBy(r => r.Rank)
                .Select(r => $"{r.Group}|{r.Rank}|{r.TeamId}|{r.Points}|{r.GoalsDiff}|{r.All.Played}|{r.All.Win}|{r.All.Draw}|{r.All.Lose}|{r.All.Goals.For}|{r.All.Goals.Against}");
            return string.Join(";", parts);
        }

        private static string SerializeTopScorers(IEnumerable<PlayerScorer> scorers)
        {
            var parts = scorers
                .OrderByDescending(s => s.Goals)
                .ThenByDescending(s => s.Assists)
                .ThenBy(s => s.PlayerId)
                .Select(s => $"{s.PlayerId}|{s.TeamId}|{s.Goals}|{s.Assists}|{s.PenaltyGoals}");
            return string.Join(";", parts);
        }

        private async Task<string> BuildStandingsSummaryAsync(ITeamRepository teamRepo, Standing standing)
        {
            var groups = standing.Rankings
                .GroupBy(r => string.IsNullOrWhiteSpace(r.Group) ? "All" : r.Group)
                .OrderBy(g => g.Key)
                .ToList();

            var lines = new List<string>();
            foreach (var group in groups)
            {
                var top = group.OrderBy(r => r.Rank).Take(4).ToList();
                var topParts = new List<string>();
                foreach (var r in top)
                {
                    var name = string.IsNullOrWhiteSpace(r.TeamName) ? await SafeGetTeamNameAsync(teamRepo, r.TeamId) : r.TeamName;
                    topParts.Add($"{r.Rank}) {name} ({r.Points} pts)");
                }
                lines.Add($"{group.Key}: {string.Join(", ", topParts)}");
            }
            return string.Join(" • ", lines);
        }

        private static string BuildTopScorersSummary(List<PlayerScorer> scorers)
        {
            var top = scorers
                .OrderByDescending(s => s.Goals)
                .ThenByDescending(s => s.Assists)
                .Take(5)
                .Select((s, idx) => $"{idx + 1}) {s.PlayerName} ({s.Goals})");

            return string.Join(", ", top);
        }

        private async Task<string> SafeGetTeamNameAsync(ITeamRepository teamRepo, int teamId)
        {
            try
            {
                var team = await teamRepo.GetByIdAsync(teamId);
                return string.IsNullOrWhiteSpace(team?.Name) ? $"Team {teamId}" : team.Name;
            }
            catch
            {
                return $"Team {teamId}";
            }
        }

        private static string Sha256Hex(string input)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }

        public static async Task UpsertIfChangedAsync(IWorldCupDigestItemRepository repo, WorldCupDigestItem next)
        {
            var existing = await repo.GetByIdAsync(next.Id);
            var now = DateTime.UtcNow;

            if (existing == null)
            {
                next.CreatedAt = now;
                next.UpdatedAt = now;
                await repo.UpsertAsync(next);
                return;
            }

            var unchanged =
                string.Equals(existing.Type, next.Type, StringComparison.Ordinal) &&
                string.Equals(existing.Title, next.Title, StringComparison.Ordinal) &&
                string.Equals(existing.Summary, next.Summary, StringComparison.Ordinal) &&
                existing.EventTime == next.EventTime &&
                existing.FixtureId == next.FixtureId &&
                existing.TeamId == next.TeamId &&
                existing.PlayerId == next.PlayerId;

            if (unchanged) return;

            next.CreatedAt = existing.CreatedAt;
            next.UpdatedAt = now;
            await repo.UpsertAsync(next);
        }
    }
}
