using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MainApp.Infrastructure.ExternalServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    /// <summary>
    /// Crawls data one league-season at a time, by tier priority (1 → 2 → 3).
    /// 
    /// Crawl order for each league-season:
    ///   1. Teams + Venues
    ///   2. Players (each team in that league-season)
    ///   3. Fixtures (every match of the season) + Standings
    ///   4. MatchDetails (current season only)
    ///   5. Predictions + Odds (upcoming fixtures only)
    ///   6. Coaches
    /// </summary>
    public sealed class LeagueSeasonWorker : BackgroundService
    {
        private readonly ILogger<LeagueSeasonWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private const int StepDelayMs = 500;

        public LeagueSeasonWorker(
            ILogger<LeagueSeasonWorker> logger,
            IServiceProvider serviceProvider)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("LeagueSeasonWorker is starting.");

            // ── Init: build league_seasons from the leagues in the DB ──
            try
            {
                await InitializeLeagueSeasonsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("LeagueSeasonWorker init cancelled.");
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "LeagueSeasonWorker: init phase failed. Will retry on next loop.");
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    LeagueSeason? current = null;
                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                        await rateLimitState.DelayIfBlockedAsync(stoppingToken);
                        var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
                        current = await lsRepo.GetNextNotYetAsync();
                    }

                    if (current == null)
                    {
                        // Check for a leftover in_progress entry (it may have stalled)
                        using var checkScope = _serviceProvider.CreateScope();
                        var lsRepo2 = checkScope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
                        var inProgress = await lsRepo2.CountByStatusAsync("in_progress");
                        var totalDone = await lsRepo2.CountByStatusAsync("done");
                        var totalNotYet = await lsRepo2.CountByStatusAsync("not_yet");
                        _logger.LogInformation("LeagueSeasonWorker: done={Done} in_progress={InProgress} not_yet={NotYet}. Waiting...",
                            totalDone, inProgress, totalNotYet);
                        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                        continue;
                    }

                    _logger.LogInformation("Crawling: L={LeagueId} S={Season} Tier={Tier}...",
                        current.LeagueId, current.Season, current.Tier);

                    // Mark in_progress
                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
                        current.Status = "in_progress";
                        current.StartedAt = DateTime.UtcNow;
                        await lsRepo.UpsertAsync(current);
                    }

                    bool ok;
                    try
                    {
                        ok = await CrawlLeagueSeasonAsync(current.LeagueId, current.Season, stoppingToken);
                    }
                    catch (ApiFootballRateLimitException ex)
                    {
                        using var scope = _serviceProvider.CreateScope();
                        var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                        await rateLimitState.DelayIfBlockedAsync(stoppingToken);

                        var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
                        current.Status = "not_yet";
                        current.LastErrorAt = DateTime.UtcNow;
                        current.Error = $"RateLimit: {ex.Message}";
                        current.RetryCount += 1;
                        await lsRepo.UpsertAsync(current);

                        continue;
                    }

                    // Mark done / failed
                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();
                        if (ok)
                        {
                            current.Status = "done";
                            current.CompletedAt = DateTime.UtcNow;
                            _logger.LogInformation("DONE: L={LeagueId} S={Season}", current.LeagueId, current.Season);
                        }
                        else
                        {
                            current.Status = "failed";
                            current.LastErrorAt = DateTime.UtcNow;
                            current.Error = "Crawl returned false";
                            _logger.LogWarning("FAILED: L={LeagueId} S={Season}", current.LeagueId, current.Season);
                        }
                        await lsRepo.UpsertAsync(current);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("LeagueSeasonWorker is stopping due to cancellation request.");
                    break;
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "LeagueSeasonWorker rate limited until {Until}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    await rateLimitState.DelayIfBlockedAsync(stoppingToken);
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "LeagueSeasonWorker: outer error.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "LeagueSeasonWorker", "OuterLoop", ex);
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
            }

            _logger.LogInformation("LeagueSeasonWorker is stopping.");
        }

        // ──────────────────────────────────────────────
        //  INIT: fetch leagues from the API → assign tiers automatically → create league_seasons
        // ──────────────────────────────────────────────
        private async Task InitializeLeagueSeasonsAsync(CancellationToken ct)
        {
            using var scope = _serviceProvider.CreateScope();
            var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
            await rateLimitState.DelayIfBlockedAsync(ct);
            var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
            var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();
            var lsRepo = scope.ServiceProvider.GetRequiredService<ILeagueSeasonRepository>();

            // Fetch leagues from API
            _logger.LogInformation("Fetching leagues from API...");
            var leagues = (await apiClient.GetLeaguesAsync(ct)).ToList();
            _logger.LogInformation("Got {Count} leagues from API.", leagues.Count);

            // Load the league_seasons that already exist
            var existingEntries = (await lsRepo.GetAllAsync()).ToDictionary(e => e.Id);

            int created = 0;
            int tierUpdated = 0;
            foreach (var league in leagues)
            {
                ct.ThrowIfCancellationRequested();

                // Auto-assign tier based on league data
                var tier = DetermineTier(league);
                league.Tier = tier;

                await leagueRepo.UpsertAsync(league);
                tierUpdated++;

                var seasons = league.Seasons
                    .Select(s => s.Year)
                    .Where(y => y > 0)
                    .Distinct()
                    .ToList();

                foreach (var season in seasons)
                {
                    var id = $"{league.Id}_{season}";
                    if (existingEntries.ContainsKey(id)) continue;

                    await lsRepo.UpsertAsync(new LeagueSeason
                    {
                        Id = id,
                        LeagueId = league.Id,
                        Season = season,
                        Tier = tier,
                        Status = "not_yet"
                    });
                    created++;
                }
            }

            _logger.LogInformation(
                "LeagueSeasonWorker init: upserted {Leagues} leagues, created {Created} new league_seasons.",
                tierUpdated, created);
        }

        /// <summary>
        /// Determines the tier automatically from the leagueId and competition type.
        ///   Tier 1 = World Cup + European top 5 + Champions League + major international competitions
        ///   Tier 2 = the remaining national leagues
        ///   Tier 3 = cups, friendlies and other non-league competitions
        /// </summary>
        private static int DetermineTier(League league)
        {
            // Tier 1: the most important leagues
            var tier1Ids = new HashSet<int>
            {
                1,   // World Cup
                2,   // Champions League
                3,   // Europa League
                4,   // Euro Championship
                6,   // Africa Cup of Nations
                9,   // Copa America
                15,  // FIFA Club World Cup
                21,  // CONCACAF Nations League
                39,  // Premier League
                40,  // Championship
                61,  // Ligue 1
                62,  // Ligue 2
                78,  // Bundesliga 1
                79,  // Bundesliga 2
                135, // Serie A
                136, // Serie B
                140, // La Liga
                141, // Segunda Division
                71,  // Serie A (Brazil)
                72,  // Serie B (Brazil)
                128, // Liga Profesional Argentina
                88,  // Eredivisie
                94,  // Primeira Liga
                203, // Süper Lig
            };

            if (tier1Ids.Contains(league.Id)) return 1;

            // Tier 2: every other league
            if (league.Type?.Equals("League", StringComparison.OrdinalIgnoreCase) == true)
                return 2;

            // Tier 3: Cup, friendly...
            return 3;
        }

        // ──────────────────────────────────────────────
        //  CRAWL 1 league-season
        // ──────────────────────────────────────────────
        private async Task<bool> CrawlLeagueSeasonAsync(int leagueId, int season, CancellationToken ct)
        {
            var criticalOk = true;

            using var scope = _serviceProvider.CreateScope();
            var apiClient = scope.ServiceProvider.GetRequiredService<IApiFootballClient>();
            var httpOptions = scope.ServiceProvider.GetRequiredService<IOptions<ApiFootballHttpClientOptions>>().Value;
            var errorLogRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();

            // ── Step 1: Teams + Venues (non-critical) ──
            _ = await CrawlTeamsAsync(scope, apiClient, httpOptions, errorLogRepo, leagueId, season, ct);

            // ── Step 2: Players (non-critical) ──
            _ = await CrawlPlayersAsync(scope, apiClient, httpOptions, errorLogRepo, leagueId, season, ct);

            // ── Step 3: Fixtures (critical) + Standings (non-critical) ──
            criticalOk &= await CrawlFixturesAsync(scope, apiClient, httpOptions, errorLogRepo, leagueId, season, ct);

            // ── Step 4: MatchDetails (current season only, non-critical) ──
            _ = await CrawlMatchDetailsAsync(scope, apiClient, httpOptions, errorLogRepo, leagueId, season, ct);

            return criticalOk;
        }

        private static async Task<bool> CrawlTeamsAsync(
            IServiceScope scope, IApiFootballClient apiClient, ApiFootballHttpClientOptions httpOptions,
            IWorkerErrorLogRepository errorLogRepo, int leagueId, int season, CancellationToken ct)
        {
            try
            {
                var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                await rateLimitState.DelayIfBlockedAsync(ct);
                var teamRepo = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
                var venueRepo = scope.ServiceProvider.GetRequiredService<IVenueRepository>();
                var r = await ApiFootballResilience.TryExecuteAsync(
                    ct2 => apiClient.GetTeamsWithVenuesAsync(leagueId, season, ct2),
                    scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>(),
                    httpOptions, $"GetTeams L={leagueId} S={season}", ct);

                if (r.Success && r.Result != null)
                {
                    foreach (var (team, venue) in r.Result)
                    {
                        await teamRepo.UpsertAsync(team);
                        if (venue.Id > 0) await venueRepo.UpsertAsync(venue);
                    }
                    return true;
                }
                return false;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ApiFootballRateLimitException) { throw; }
            catch (Exception ex)
            {
                _ = WorkerErrorLogger.LogAsync(errorLogRepo,
                    scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>(),
                    "LeagueSeasonWorker", "Teams", ex, leagueId, season);
                return false;
            }
        }

        private static async Task<bool> CrawlPlayersAsync(
            IServiceScope scope, IApiFootballClient apiClient, ApiFootballHttpClientOptions httpOptions,
            IWorkerErrorLogRepository errorLogRepo, int leagueId, int season, CancellationToken ct)
        {
            try
            {
                var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                await rateLimitState.DelayIfBlockedAsync(ct);
                var playerRepo = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
                var logger = scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>();

                // Load teams from the API (not the DB, where a team may not exist yet)
                var teamsResult = await ApiFootballResilience.TryExecuteAsync(
                    ct2 => apiClient.GetTeamsWithVenuesAsync(leagueId, season, ct2),
                    logger, httpOptions, $"GetTeamsForPlayers L={leagueId} S={season}", ct);

                if (!teamsResult.Success || teamsResult.Result == null) return false;

                var teamIds = teamsResult.Result.Select(x => x.Team.Id).Where(id => id > 0).Distinct().ToList();
                var allOk = true;

                foreach (var teamId in teamIds)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var pr = await ApiFootballResilience.TryExecuteAsync(
                            ct2 => apiClient.GetPlayersByTeamAsync(teamId, season, ct2),
                            logger, httpOptions, $"GetPlayers T={teamId} S={season}", ct);

                        if (pr.Success && pr.Result != null)
                        {
                            foreach (var p in pr.Result) await playerRepo.UpsertAsync(p);
                        }
                        else allOk = false;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (ApiFootballRateLimitException) { throw; }
                    catch (Exception ex)
                    {
                        _ = WorkerErrorLogger.LogAsync(errorLogRepo, logger, "LeagueSeasonWorker",
                            $"Players.Team{teamId}", ex, leagueId, season);
                        allOk = false;
                    }

                    await Task.Delay(StepDelayMs, ct);
                }

                return allOk;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ApiFootballRateLimitException) { throw; }
            catch (Exception ex)
            {
                _ = WorkerErrorLogger.LogAsync(errorLogRepo,
                    scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>(),
                    "LeagueSeasonWorker", "Players", ex, leagueId, season);
                return false;
            }
        }

        private static async Task<bool> CrawlFixturesAsync(
            IServiceScope scope, IApiFootballClient apiClient, ApiFootballHttpClientOptions httpOptions,
            IWorkerErrorLogRepository errorLogRepo, int leagueId, int season, CancellationToken ct)
        {
            var fixturesOk = true; // Only fixtures are critical
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>();

            try
            {
                var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                await rateLimitState.DelayIfBlockedAsync(ct);
                var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                var standingsRepo = scope.ServiceProvider.GetRequiredService<IStandingRepository>();
                var predictionRepo = scope.ServiceProvider.GetRequiredService<IMatchPredictionRepository>();
                var oddsRepo = scope.ServiceProvider.GetRequiredService<IMatchOddsRepository>();
                var redisCache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();

                // ── Fixtures (critical) ──
                var fixturesResult = await ApiFootballResilience.TryExecuteAsync(
                    ct2 => apiClient.GetFixturesByLeagueAsync(leagueId, season, ct2),
                    logger, httpOptions, $"GetFixtures L={leagueId} S={season}", ct);

                if (fixturesResult.Success)
                {
                    if (fixturesResult.Result != null)
                    {
                        var upcomingLimit = DateTime.UtcNow.AddDays(14);
                        foreach (var f in fixturesResult.Result)
                        {
                            await fixtureRepo.UpsertAsync(f);

                            // Only fetch Predictions/Odds for upcoming fixtures (saves API calls)
                            if (f.Date > DateTime.UtcNow && f.Date <= upcomingLimit)
                            {
                                try
                                {
                                    var predR = await ApiFootballResilience.TryExecuteAsync(
                                        ct2 => apiClient.GetPredictionAsync(f.Id, ct2),
                                        logger, httpOptions, $"GetPrediction F={f.Id}", ct);
                                    if (predR.Success && predR.Result != null)
                                        await predictionRepo.UpsertAsync(predR.Result);
                                }
                                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                                catch (ApiFootballRateLimitException) { throw; }
                                catch { /* non-critical */ }

                                await Task.Delay(StepDelayMs, ct);

                                try
                                {
                                    var oddsR = await ApiFootballResilience.TryExecuteAsync(
                                        ct2 => apiClient.GetOddsAsync(f.Id, ct2),
                                        logger, httpOptions, $"GetOdds F={f.Id}", ct);
                                    if (oddsR.Success && oddsR.Result != null)
                                        await oddsRepo.UpsertAsync(oddsR.Result);
                                }
                                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                                catch (ApiFootballRateLimitException) { throw; }
                                catch { /* non-critical */ }

                                await Task.Delay(StepDelayMs, ct);
                            }
                        }

                        await redisCache.IncrementAsync("v:fixtures:list");
                    }
                    // Even if Result is null/empty, don't mark as failed - maybe that league-season just has no fixtures
                }
                else fixturesOk = false;

                // ── Standings (non-critical) ──
                try
                {
                    var standingsResult = await ApiFootballResilience.TryExecuteAsync(
                        ct2 => apiClient.GetStandingsAsync(leagueId, season, ct2),
                        logger, httpOptions, $"GetStandings L={leagueId} S={season}", ct);

                    if (standingsResult.Success && standingsResult.Result != null)
                    {
                        await standingsRepo.UpsertAsync(standingsResult.Result);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (ApiFootballRateLimitException) { throw; }
                catch { /* non-critical, don't fail the whole crawl */ }

                await Task.Delay(StepDelayMs, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ApiFootballRateLimitException) { throw; }
            catch (Exception ex)
            {
                _ = WorkerErrorLogger.LogAsync(errorLogRepo, logger, "LeagueSeasonWorker", "Fixtures", ex, leagueId, season);
                fixturesOk = false;
            }

            return fixturesOk;
        }

        private static async Task<bool> CrawlMatchDetailsAsync(
            IServiceScope scope, IApiFootballClient apiClient, ApiFootballHttpClientOptions httpOptions,
            IWorkerErrorLogRepository errorLogRepo, int leagueId, int season, CancellationToken ct)
        {
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<LeagueSeasonWorker>>();
            var currentYear = DateTime.UtcNow.Year;

            // Only crawl MatchDetails for the current or a future season
            if (season < currentYear)
            {
                logger.LogInformation("Skipping MatchDetails for past season L={L} S={S}", leagueId, season);
                return true;
            }

            try
            {
                var rateLimitState = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                await rateLimitState.DelayIfBlockedAsync(ct);
                var fixtureRepo = scope.ServiceProvider.GetRequiredService<IFixtureRepository>();
                var matchDetailsRepo = scope.ServiceProvider.GetRequiredService<IMatchDetailsRepository>();

                var fixtures = (await fixtureRepo.GetByLeagueAndSeasonAsync(leagueId, season)).ToList();
                logger.LogInformation("Fetching MatchDetails for L={L} S={S}: {Count} fixtures", leagueId, season, fixtures.Count);

                var allOk = true;
                var batchSize = 5;
                for (int i = 0; i < fixtures.Count; i += batchSize)
                {
                    ct.ThrowIfCancellationRequested();
                    var batch = fixtures.Skip(i).Take(batchSize).ToList();

                    foreach (var fixture in batch)
                    {
                        try
                        {
                            var md = await ApiFootballResilience.TryExecuteAsync(
                                ct2 => apiClient.GetMatchDetailsAsync(fixture.Id, ct2),
                                logger, httpOptions, $"GetMatchDetails F={fixture.Id}", ct);

                            if (md.Success && md.Result != null)
                            {
                                await matchDetailsRepo.UpsertAsync(md.Result);
                            }
                            else allOk = false;
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                        catch (ApiFootballRateLimitException) { throw; }
                        catch (Exception ex)
                        {
                            _ = WorkerErrorLogger.LogAsync(errorLogRepo, logger, "LeagueSeasonWorker",
                                $"MatchDetails.F{fixture.Id}", ex, leagueId, season);
                            allOk = false;
                        }

                        await Task.Delay(StepDelayMs, ct);
                    }
                }

                return allOk;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ApiFootballRateLimitException) { throw; }
            catch (Exception ex)
            {
                _ = WorkerErrorLogger.LogAsync(errorLogRepo, logger, "LeagueSeasonWorker", "MatchDetails", ex, leagueId, season);
                return false;
            }
        }
    }
}
