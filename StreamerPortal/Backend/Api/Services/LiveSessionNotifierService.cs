using Api.Hubs;
using Application.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Services
{
    public class LiveSessionNotifierService : BackgroundService
    {
        private readonly IHubContext<LiveSessionHub> _hubContext;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<LiveSessionNotifierService> _logger;

        public LiveSessionNotifierService(
            IHubContext<LiveSessionHub> hubContext,
            IServiceScopeFactory scopeFactory,
            ILogger<LiveSessionNotifierService> logger)
        {
            _hubContext = hubContext;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var repo = scope.ServiceProvider.GetRequiredService<IStreamSessionRepository>();
                    var sessions = await repo.GetByStatusAsync("live", 200, null);

                    var payload = new List<object>(sessions.Count);
                    foreach (var s in sessions)
                    {
                        payload.Add(new
                        {
                            id = s.Id,
                            streamerId = s.StreamerId,
                            streamerNickname = s.StreamerNickname,
                            title = s.Title,
                            status = s.Status,
                            startDatetime = s.StartDatetime,
                            endDatetime = s.EndDatetime,
                            playUrl = s.PlayUrl,
                            createdAt = s.CreatedAt
                        });
                    }

                    await _hubContext.Clients.All.SendAsync("ReceiveLiveSessions", payload, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error broadcasting live sessions.");
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

