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
    public class InfrequentDataWorker : BackgroundService
    {
        private readonly ILogger<InfrequentDataWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly StaticDataWorkerOptions _options;

        public InfrequentDataWorker(
            ILogger<InfrequentDataWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<StaticDataWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("InfrequentDataWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("InfrequentDataWorker is disabled.");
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
                    var countryRepo = scope.ServiceProvider.GetRequiredService<ICountryRepository>();
                    var leagueRepo = scope.ServiceProvider.GetRequiredService<ILeagueRepository>();
                    var teamRepo = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
                    var coachRepo = scope.ServiceProvider.GetRequiredService<ICoachRepository>();
                    var syncRepo = scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>();
                    var tracker = new SyncTracker(syncRepo, _logger);

                    // ── Countries ──
                    hadSkipped |= !await SyncStepAsync("Countries", 0, 0,
                        async () =>
                        {
                            var r = await ApiFootballResilience.TryExecuteAsync(
                                ct => apiClient.GetCountriesAsync(ct), _logger, httpOptions, "GetCountries", stoppingToken);
                            if (r.Success && r.Result != null)
                                foreach (var c in r.Result) await countryRepo.UpsertAsync(c);
                            return r.Success;
                        },
                        tracker, _options.StepDelayMs, stoppingToken);

                    // ── Leagues ──
                    hadSkipped |= !await SyncStepAsync("Leagues", 0, 0,
                        async () =>
                        {
                            var r = await ApiFootballResilience.TryExecuteAsync(
                                ct => apiClient.GetLeaguesAsync(ct), _logger, httpOptions, "GetLeagues", stoppingToken);
                            if (r.Success && r.Result != null)
                                foreach (var l in r.Result) await leagueRepo.UpsertAsync(l);
                            return r.Success;
                        },
                        tracker, _options.StepDelayMs, stoppingToken);

                    // ── Coaches ──
                    hadSkipped |= !await SyncStepAsync("Coaches", 0, 0,
                        async () =>
                        {
                            var allTeams = (await teamRepo.GetAllAsync()).ToList();
                            _logger.LogInformation("Syncing coaches for {Count} teams...", allTeams.Count);
                            var ok = true;
                            foreach (var team in allTeams)
                            {
                                stoppingToken.ThrowIfCancellationRequested();
                                var r = await ApiFootballResilience.TryExecuteAsync(
                                    ct => apiClient.GetCoachesByTeamAsync(team.Id, ct), _logger, httpOptions,
                                    $"GetCoachesByTeam:{team.Id}", stoppingToken);
                                if (r.Success && r.Result != null)
                                    foreach (var c in r.Result) await coachRepo.UpsertAsync(c);
                                else ok = false;
                                await Task.Delay(_options.StepDelayMs, stoppingToken);
                            }
                            return ok;
                        },
                        tracker, _options.StepDelayMs, stoppingToken);

                    _logger.LogInformation("InfrequentDataWorker sync completed.");
                }
                catch (ApiFootballRateLimitException ex)
                {
                    _logger.LogWarning(ex, "Rate limited until {Until}.", ex.BlockedUntilUtc);
                    using var scope = _serviceProvider.CreateScope();
                    var rls = scope.ServiceProvider.GetRequiredService<IApiFootballRateLimitState>();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "InfrequentDataWorker", "OuterLoop", ex);
                    await rls.DelayIfBlockedAsync(stoppingToken);
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation("InfrequentDataWorker is stopping due to cancellation request.");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "InfrequentDataWorker error.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "InfrequentDataWorker", "OuterLoop", ex);
                    hadSkipped = true;
                }

                await Task.Delay(hadSkipped ? TimeSpan.FromMinutes(5) : _options.Interval, stoppingToken);
            }
        }

        private async Task<bool> SyncStepAsync(string dataType, int leagueId, int season,
            Func<Task<bool>> action, SyncTracker tracker, int stepDelayMs, CancellationToken ct)
        {
            if (!await tracker.TryMarkStartedAsync(dataType, leagueId, season))
                return true; // already done

            try
            {
                var ok = await action();
                if (ok && !ct.IsCancellationRequested)
                {
                    await tracker.MarkDoneAsync(dataType, leagueId, season);
                    await Task.Delay(stepDelayMs, ct);
                    return true;
                }
            }
            catch (ApiFootballRateLimitException ex)
            {
                await tracker.MarkFailedAsync(dataType, leagueId, season, $"RateLimit: {ex.BlockedUntilUtc}");
                throw; // re-throw so the outer catch handles the block delay
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                await tracker.MarkFailedAsync(dataType, leagueId, season, ex.Message);
            }

            return false;
        }
    }
}
