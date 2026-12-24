using MainApp.Api.Hubs;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MainApp.Api.Services
{
    public class LiveRoomNotifierService : BackgroundService
    {
        private const string CacheKey = "livestream:live_rooms";
        private static readonly TimeSpan AvatarCacheTtl = TimeSpan.FromMinutes(2);

        private readonly IRedisCacheService _cache;
        private readonly IHubContext<LiveRoomHub> _hubContext;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<LiveRoomNotifierService> _logger;
        private readonly LiveRoomViewerTracker _viewers;
        private readonly object _avatarCacheLock = new();
        private readonly Dictionary<string, (DateTime FetchedAtUtc, StreamerPortalUserAvatar? Avatar)> _avatarCache = new();

        public LiveRoomNotifierService(
            IRedisCacheService cache,
            IHubContext<LiveRoomHub> hubContext,
            IServiceScopeFactory scopeFactory,
            LiveRoomViewerTracker viewers,
            ILogger<LiveRoomNotifierService> logger)
        {
            _cache = cache;
            _hubContext = hubContext;
            _scopeFactory = scopeFactory;
            _viewers = viewers;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var livestreamService = scope.ServiceProvider.GetRequiredService<LivestreamService>();
                    var streamerUsers = scope.ServiceProvider.GetRequiredService<IStreamerPortalUserRepository>();
                    var liveRooms = await livestreamService.GetActiveRoomsAsync();

                    var payload = new List<object>();
                    foreach (var r in liveRooms)
                    {
                        var avatarUrl = await GetAvatarUrlAsync(streamerUsers, r.StreamerId);
                        payload.Add(new
                        {
                            id = r.Id,
                            name = r.Title,
                            nickname = r.StreamerNickname,
                            avatar_url = avatarUrl,
                            start_datetime = r.StartDatetime,
                            push_url = r.PushUrl,
                            play_url = r.PlayUrl,
                            isActive = true,
                            viewers = _viewers.GetCount(r.Id)
                        });
                    }

                    var json = JsonSerializer.Serialize(payload);
                    await _cache.SetStringAsync(CacheKey, json, TimeSpan.FromSeconds(15));

                    await _hubContext.Clients.All.SendAsync("ReceiveLiveRooms", payload, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error updating live rooms cache / SignalR broadcast.");
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        private async Task<string?> GetAvatarUrlAsync(IStreamerPortalUserRepository users, string streamerId)
        {
            if (string.IsNullOrWhiteSpace(streamerId))
            {
                return null;
            }

            StreamerPortalUserAvatar? avatar;
            var now = DateTime.UtcNow;

            lock (_avatarCacheLock)
            {
                if (_avatarCache.TryGetValue(streamerId, out var entry) && now - entry.FetchedAtUtc < AvatarCacheTtl)
                {
                    avatar = entry.Avatar;
                    return avatar == null ? null : $"/api/livestream/streamers/{streamerId}/avatar?v={avatar.UpdatedAtUtc.Ticks}";
                }
            }

            avatar = await users.GetAvatarAsync(streamerId);
            lock (_avatarCacheLock)
            {
                _avatarCache[streamerId] = (now, avatar);
            }

            return avatar == null ? null : $"/api/livestream/streamers/{streamerId}/avatar?v={avatar.UpdatedAtUtc.Ticks}";
        }
    }
}
