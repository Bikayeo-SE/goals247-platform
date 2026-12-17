using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.SignalR;
using MainApp.Api.Hubs;
using StackExchange.Redis;
using MainApp.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;

namespace MainApp.Api.Services
{
    public class LiveMatchNotifierService : BackgroundService
    {
        private readonly IConnectionMultiplexer _redis;
        private readonly IHubContext<LiveMatchHub> _hubContext;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<LiveMatchNotifierService> _logger;
            private readonly LiveFixtureSubscriptionStore _subscriptions;

        public LiveMatchNotifierService(
            IConnectionMultiplexer redis, 
            IHubContext<LiveMatchHub> hubContext, 
            IServiceScopeFactory scopeFactory,
            ILogger<LiveMatchNotifierService> logger,
            LiveFixtureSubscriptionStore subscriptions)
        {
            _redis = redis;
            _hubContext = hubContext;
            _scopeFactory = scopeFactory;
            _logger = logger;
            _subscriptions = subscriptions;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("LiveMatchNotifierService is starting. Subscribing to Redis channel 'live_fixtures_channel'...");

            var subscriber = _redis.GetSubscriber();
            
            await subscriber.SubscribeAsync(RedisChannel.Literal("live_fixtures_channel"), async (channel, message) =>
            {
                try
                {
                    _logger.LogInformation("Received message on live_fixtures_channel. Broadcasting to SignalR clients...");

                    using var scope = _scopeFactory.CreateScope();
                    var fixtureService = scope.ServiceProvider.GetRequiredService<FixtureService>();
                    var liveFixtures = await fixtureService.GetLiveFixturesAsync();
                    
                    await _hubContext.Clients.All.SendAsync("ReceiveLiveMatches", liveFixtures, stoppingToken);

                    // Push realtime detail for the fixtures that currently have viewers (subscribers).
                    var subscribedFixtureIds = _subscriptions.GetSubscribedFixtureIds();
                    foreach (var fixtureId in subscribedFixtureIds)
                    {
                        if (!_subscriptions.HasSubscribers(fixtureId)) continue;

                        try
                        {
                            var fixture = await fixtureService.GetFixtureByIdAsync(fixtureId);
                            var details = await fixtureService.GetMatchDetailsAsync(fixtureId);
                            var odds = await fixtureService.GetOddsAsync(fixtureId);
                            var prediction = await fixtureService.GetPredictionAsync(fixtureId);
                            object? h2h = null;

                            if (fixture != null)
                            {
                                h2h = await fixtureService.GetH2HAsync(fixture.HomeTeamId, fixture.AwayTeamId);
                            }

                            var payload = new
                            {
                                Fixture = fixture,
                                Details = details,
                                Odds = odds,
                                Prediction = prediction,
                                H2H = h2h
                            };

                            await _hubContext.Clients.Group($"fixture:{fixtureId}")
                                .SendAsync("ReceiveFixtureDetail", fixtureId, payload, stoppingToken);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to push fixture detail realtime for fixtureId={FixtureId}.", fixtureId);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing live fixtures notification.");
                }
            });

            // Keep the service alive
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(1000, stoppingToken);
            }
        }
    }
}
