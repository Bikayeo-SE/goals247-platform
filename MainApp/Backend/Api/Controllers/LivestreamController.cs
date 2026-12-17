using System;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class LivestreamController : ControllerBase
    {
        private const string CacheKey = "livestream:live_rooms";

        private readonly LivestreamService _livestreamService;
        private readonly FixtureService _fixtureService;
        private readonly IRedisCacheService _cache;
        private readonly MainApp.Api.Services.LiveRoomViewerTracker _viewers;
        private readonly IStreamerPortalUserRepository _streamerPortalUsers;

        public LivestreamController(
            LivestreamService livestreamService, 
            FixtureService fixtureService,
            IRedisCacheService cache, 
            MainApp.Api.Services.LiveRoomViewerTracker viewers, 
            IStreamerPortalUserRepository streamerPortalUsers)
        {
            _livestreamService = livestreamService;
            _fixtureService = fixtureService;
            _cache = cache;
            _viewers = viewers;
            _streamerPortalUsers = streamerPortalUsers;
        }

        [HttpPost("create")]
        public async Task<IActionResult> CreateRoom([FromBody] CreateRoomRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.StreamerId) || string.IsNullOrWhiteSpace(request.Title))
            {
                return BadRequest("StreamerId and Title are required.");
            }

            var room = await _livestreamService.CreateRoomAsync(request.StreamerId, request.Title);
            return Ok(room);
        }

        [HttpGet("rooms")]
        public async Task<IActionResult> GetRooms()
        {
            var cached = await _cache.GetStringAsync(CacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                return new ContentResult
                {
                    Content = cached,
                    ContentType = "application/json",
                    StatusCode = 200
                };
            }

            var rooms = await _livestreamService.GetActiveRoomsAsync();
            var payload = new List<LivestreamRoomDto>();
            foreach (var r in rooms)
            {
                var dto = await BuildLiveRoomDtoAsync(r);
                payload.Add(dto);
            }

            var json = JsonSerializer.Serialize(payload);
            await _cache.SetStringAsync(CacheKey, json, System.TimeSpan.FromSeconds(15));

            return Ok(payload);
        }

        [HttpGet("rooms/{id}")]
        public async Task<IActionResult> GetRoomById(string id)
        {
            var room = await _livestreamService.GetRoomByIdAsync(id);
            if (room == null)
            {
                return NotFound();
            }
            
            var dto = await BuildLiveRoomDtoAsync(room);
            return Ok(dto);
        }

        private async Task<LivestreamRoomDto> BuildLiveRoomDtoAsync(Domain.Entities.LiveRoom room)
        {
            var dto = new LivestreamRoomDto
            {
                Id = room.Id,
                Name = room.Title,
                Nickname = room.StreamerNickname,
                AvatarUrl = await BuildAvatarUrlAsync(room.StreamerId),
                ThumbnailUrl = await BuildThumbnailUrlAsync(room),
                StartDatetime = room.StartDatetime,
                PushUrl = room.PushUrl,
                PlayUrl = room.PlayUrl,
                IsActive = room.Status == "Active",
                Viewers = _viewers.GetCount(room.Id),
                FixtureId = room.FixtureId
            };

            // Enrich with match data if fixtureId is set
            if (room.FixtureId.HasValue)
            {
                var fixture = await _fixtureService.GetFixtureByIdAsync(room.FixtureId.Value);
                if (fixture != null)
                {
                    dto.HomeTeam = fixture.HomeTeamName;
                    dto.AwayTeam = fixture.AwayTeamName;
                    dto.HomeTeamLogo = fixture.HomeTeamLogo;
                    dto.AwayTeamLogo = fixture.AwayTeamLogo;
                    dto.MatchStatus = fixture.Status;
                    dto.MatchScore = $"{fixture.HomeScore}-{fixture.AwayScore}";
                    dto.MatchTime = GetMatchTimeDisplay(fixture);
                    dto.VenueName = fixture.VenueName;
                }
            }

            return dto;
        }

        private string GetMatchTimeDisplay(FixtureDto fixture)
        {
            if (fixture == null) return string.Empty;

            var liveStatuses = new[] { "LIVE", "1H", "2H", "HT", "ET", "BT", "P", "SUSP", "INT" };
            if (liveStatuses.Contains(fixture.Status))
            {
                return $"Live - {fixture.Elapsed}'";
            }

            if (fixture.Status == "FT" || fixture.Status == "AET" || fixture.Status == "PEN")
            {
                return "Match Ended";
            }

            if (fixture.Date != DateTime.MinValue)
            {
                var diff = fixture.Date - DateTime.UtcNow;
                if (diff.TotalHours < 24 && diff.TotalHours > 0)
                {
                    return $"{(int)diff.TotalHours}h {(int)diff.Minutes}m";
                }
                return fixture.Date.ToString("yyyy-MM-dd HH:mm");
            }

            return "Upcoming";
        }

        private async Task<string?> BuildAvatarUrlAsync(string streamerId)
        {
            var avatar = await _streamerPortalUsers.GetAvatarAsync(streamerId);
            return avatar == null ? null : $"/api/livestream/streamers/{streamerId}/avatar?v={avatar.UpdatedAtUtc.Ticks}";
        }

        private async Task<string?> BuildThumbnailUrlAsync(Domain.Entities.LiveRoom room)
        {
            if (room?.ThumbnailData == null)
                return null;

            return $"/api/livestream/streamers/thumbnails/{room.Id}?v={room.ThumbnailUpdatedAt?.Ticks}";
        }
    }

    public class CreateRoomRequest
    {
        public string StreamerId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
    }
}
