using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public sealed class ViewerActivationWorker : BackgroundService
    {
        private readonly ILogger<ViewerActivationWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly ViewerActivationWorkerOptions _options;

        public ViewerActivationWorker(
            ILogger<ViewerActivationWorker> logger,
            IServiceProvider serviceProvider,
            IOptions<ViewerActivationWorkerOptions> options)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("ViewerActivationWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("ViewerActivationWorker is disabled via configuration.");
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
                    _logger.LogError(ex, "Error occurred executing ViewerActivationWorker.");
                }

                await Task.Delay(_options.Interval, stoppingToken);
            }
        }

        private async Task RunOnceAsync(CancellationToken stoppingToken)
        {
            var nowUtc = DateTime.UtcNow;

            using var scope = _serviceProvider.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<AppSettingService>();
            var users = scope.ServiceProvider.GetRequiredService<IViewerUserRepository>();

            var delayDays = await settings.GetViewerActivationDelayDaysAsync();
            var cutoffUtc = nowUtc.AddDays(-delayDays);

            var batchSize = _options.BatchSize <= 0 ? 500 : Math.Min(_options.BatchSize, 5000);
            var eligible = (await users.GetInactiveEligibleForActivationAsync(cutoffUtc, batchSize)).ToList();
            if (eligible.Count == 0) return;

            await users.SetActiveAsync(eligible.Select(x => x.Id), nowUtc);
            _logger.LogInformation("ViewerActivationWorker activated {Count} users (delayDays={DelayDays}).", eligible.Count, delayDays);
        }
    }
}

