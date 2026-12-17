using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Infrastructure.ExternalServices;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public class MasterDataWorker : BackgroundService
    {
        private readonly ILogger<MasterDataWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly MasterDataWorkerOptions _options;

        public MasterDataWorker(
            ILogger<MasterDataWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<MasterDataWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("MasterDataWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("MasterDataWorker is disabled.");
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
                    var teamRepo = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
                    var venueRepo = scope.ServiceProvider.GetRequiredService<IVenueRepository>();
                    var playerRepo = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
                    var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>();
                    var errorLogRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    var tracker = new SyncTracker(syncRepo, _logger);

                    var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();
                    var currentYear = DateTime.UtcNow.Year;
                    var allLeagues = (await leagueRepo.GetAllAsync()).ToList();

                    // Check MatchDetails coverage
                    var mdList = (await syncRepo.GetByTypeAsync("MatchDetails")).ToList();
                    if (mdList.Count > 0)
                    {
                        var doneCount = mdList.Count(t => t.Status == "done");
                        var coverage = (double)doneCount / mdList.Count;
                        if (coverage < 0.8)
                        {
                            _logger.LogInformation("Skipping MasterDataWorker - MatchDetails coverage {Coverage:P1}", coverage);
                            await Task.Delay(_options.Interval, stoppingToken);
                            continue;
                        }
                    }

                    foreach (var league in allLeagues)
                    {
                        if (stoppingToken.IsCancellationRequested) break;

                        var leagueId = league.Id;
                        var seasons = league.Seasons
                            .Select(s => s.Year)
                            .Where(y => y > 0 && y <= currentYear)
                            .Distinct()
                            .OrderBy(y => y)
                            .ToList();

                        foreach (var season in seasons)
                        {
                            if (stoppingToken.IsCancellationRequested) break;

                            // ── Teams & Venues ──
                            if (await tracker.TryMarkStartedAsync("Teams", leagueId, season))
                            {
                                try
                                {
                                    _logger.LogInformation("Fetching Teams L={LeagueId} S={Season}...", leagueId, season);
                                    var r = await ApiFootballResilience.TryExecuteAsync(
                                        ct => apiClient.GetTeamsWithVenuesAsync(leagueId, season, ct),
                                        _logger, httpOptions, $"GetTeams L={leagueId} S={season}", stoppingToken);

                                    if (r.Success && r.Result != null)
                                    {
                                        foreach (var (team, venue) in r.Result)
                                        {
                                            await teamRepo.UpsertAsync(team);
                                            if (venue.Id > 0) await venueRepo.UpsertAsync(venue);
                                        }
                                        await tracker.MarkDoneAsync("Teams", leagueId, season);
                                    }
                                    else
                                    {
                                        _logger.LogWarning("Teams L={LeagueId} S={Season}: API failed", leagueId, season);
                                        hadSkipped = true;
                                    }
                                }
                                catch (ApiFootballRateLimitException)
                                {
                                    await tracker.MarkFailedAsync("Teams", leagueId, season, "RateLimit");
                                    throw;
                                }
                                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                                {
                                    await tracker.MarkFailedAsync("Teams", leagueId, season, "Canceled");
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    await tracker.MarkFailedAsync("Teams", leagueId, season, ex.Message);
                                    _ = WorkerErrorLogger.LogAsync(errorLogRepo, _logger, "MasterDataWorker", "Teams", ex, leagueId, season);
                                    hadSkipped = true;
                                }

                                await Task.Delay(_options.StepDelayMs, stoppingToken);
                            }

                            // ── Players ──
                            if (await tracker.TryMarkStartedAsync("Players", leagueId, season))
                            {
                                try
                                {
                                    var teamsResult = await ApiFootballResilience.TryExecuteAsync(
                                        ct => apiClient.GetTeamsWithVenuesAsync(leagueId, season, ct),
                                        _logger, httpOptions, $"GetTeamsForPlayers L={leagueId} S={season}", stoppingToken);

                                    if (teamsResult.Success && teamsResult.Result != null)
                                    {
                                        var teamIds = teamsResult.Result.Select(x => x.Team.Id).Where(id => id > 0).ToList();
                                        var allOk = true;

                                        foreach (var teamId in teamIds)
                                        {
                                            stoppingToken.ThrowIfCancellationRequested();
                                            _logger.LogInformation("Fetching Players T={TeamId} S={Season}...", teamId, season);
                                            var pr = await ApiFootballResilience.TryExecuteAsync(
                                                ct => apiClient.GetPlayersByTeamAsync(teamId, season, ct),
                                                _logger, httpOptions, $"GetPlayers T={teamId} S={season}", stoppingToken);

                                            if (pr.Success && pr.Result != null)
                                            {
                                                foreach (var p in pr.Result) await playerRepo.UpsertAsync(p);
                                            }
                                            else allOk = false;

                                            await Task.Delay(_options.StepDelayMs, stoppingToken);
                                        }

                                        if (allOk)
                                            await tracker.MarkDoneAsync("Players", leagueId, season);
                                        else
                                            hadSkipped = true;
                                    }
                                    else
                                    {
                                        hadSkipped = true;
                                    }
                                }
                                catch (ApiFootballRateLimitException)
                                {
                                    await tracker.MarkFailedAsync("Players", leagueId, season, "RateLimit");
                                    throw;
                                }
                                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                                {
                                    await tracker.MarkFailedAsync("Players", leagueId, season, "Canceled");
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    await tracker.MarkFailedAsync("Players", leagueId, season, ex.Message);
                                    _ = WorkerErrorLogger.LogAsync(errorLogRepo, _logger, "MasterDataWorker", "Players", ex, leagueId, season);
                                    hadSkipped = true;
                                }

                                await Task.Delay(_options.StepDelayMs, stoppingToken);
                            }
                        }
                    }

                    _logger.LogInformation("MasterDataWorker sync completed.");
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "Rate limited until {Until}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rls = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "MasterDataWorker", "OuterLoop", ex);
                    await rls.DelayIfBlockedAsync(stoppingToken);
                    hadSkipped = true;
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("MasterDataWorker is stopping due to cancellation request.");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "MasterDataWorker error.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "MasterDataWorker", "OuterLoop", ex);
                    hadSkipped = true;
                }

                await Task.Delay(hadSkipped ? TimeSpan.FromMinutes(5) : _options.Interval, stoppingToken);
            }
        }
    }
}
