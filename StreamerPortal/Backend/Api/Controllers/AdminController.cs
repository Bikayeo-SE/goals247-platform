using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly IAdminService _adminService;

        public AdminController(IAdminService adminService)
        {
            _adminService = adminService;
        }

        public class CreateStreamerRequest
        {
            public string Username { get; set; } = null!;
            public string Password { get; set; } = null!;
        }

        public class UpdateUserProfileRequest
        {
            public string Name { get; set; } = null!;
            public string Nickname { get; set; } = null!;
            public DateTime Birthday { get; set; }
            public string Email { get; set; } = null!;
        }

        public class AddHourlyRateRequest
        {
            public decimal RatePerHour { get; set; }
            public DateTimeOffset EffectiveFrom { get; set; }
        }

        [HttpGet("streamers")]
        public async Task<IActionResult> GetStreamers()
        {
            var streamers = await _adminService.GetStreamersAsync();
            return Ok(streamers.Select(s => new
            {
                s.Id,
                s.Username,
                s.Nickname,
                avatarUpdatedAt = s.AvatarUpdatedAt,
                avatarUrl = s.AvatarUpdatedAt.HasValue && s.AvatarData != null && s.AvatarData.Length > 0 ? $"/api/users/{s.Id}/avatar?v={s.AvatarUpdatedAt.Value.Ticks}" : null
            }));
        }

        [HttpPost("streamers")]
        public async Task<IActionResult> CreateStreamer([FromBody] CreateStreamerRequest request)
        {
            var user = await _adminService.CreateStreamerAsync(request.Username, request.Password);
            if (user == null)
            {
                return BadRequest(new { message = "Username already exists." });
            }

            return Ok(new { user.Id, user.Username });
        }

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            var users = await _adminService.GetUsersAsync();
            return Ok(users.Select(u => new
            {
                u.Id,
                u.Username,
                u.Role,
                u.Name,
                u.Nickname,
                u.Birthday,
                u.Email,
                profileComplete = u.ProfileComplete,
                avatarUpdatedAt = u.AvatarUpdatedAt,
                avatarUrl = u.AvatarUpdatedAt.HasValue && u.AvatarData != null && u.AvatarData.Length > 0 ? $"/api/users/{u.Id}/avatar?v={u.AvatarUpdatedAt.Value.Ticks}" : null
            }));
        }

        [HttpPut("users/{id}")]
        public async Task<IActionResult> UpdateUserProfile(string id, [FromBody] UpdateUserProfileRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.Name) ||
                string.IsNullOrWhiteSpace(request.Nickname) ||
                string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new { message = "Profile fields are required." });
            }

            try
            {
                var user = await _adminService.UpdateUserProfileAsync(id, request.Name, request.Nickname, request.Birthday, request.Email);
                if (user == null)
                {
                    return NotFound(new { message = "User not found." });
                }

                return Ok(new
                {
                    user.Id,
                    user.Username,
                    user.Role,
                    user.Name,
                    user.Nickname,
                    user.Birthday,
                    user.Email,
                    profileComplete = user.ProfileComplete,
                    avatarUpdatedAt = user.AvatarUpdatedAt,
                    avatarUrl = user.AvatarUpdatedAt.HasValue && user.AvatarData != null && user.AvatarData.Length > 0 ? $"/api/users/{user.Id}/avatar?v={user.AvatarUpdatedAt.Value.Ticks}" : null
                });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("streamers/{streamerId}/hourly-rates")]
        public async Task<IActionResult> GetStreamerHourlyRates(string streamerId, [FromQuery] int limit = 50)
        {
            var result = await _adminService.GetStreamerRatesAsync(streamerId, Math.Clamp(limit, 1, 200));
            if (result == null)
            {
                return NotFound(new { message = "Streamer not found." });
            }

            return Ok(result);
        }

        [HttpPost("streamers/{streamerId}/hourly-rates")]
        public async Task<IActionResult> AddStreamerHourlyRate(string streamerId, [FromBody] AddHourlyRateRequest request)
        {
            if (request == null || request.RatePerHour <= 0m)
            {
                return BadRequest(new { message = "RatePerHour must be greater than 0." });
            }

            try
            {
                var result = await _adminService.AddStreamerRateAsync(streamerId, request.RatePerHour, request.EffectiveFrom.UtcDateTime);
                if (result == null)
                {
                    return NotFound(new { message = "Streamer not found." });
                }

                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("sessions")]
        public async Task<IActionResult> GetSessions([FromQuery] string status = "live", [FromQuery] string? nickname = null, [FromQuery] int limit = 100)
        {
            status = (status ?? string.Empty).Trim().ToLowerInvariant();
            if (status != "live" && status != "end" && status != "new")
            {
                return BadRequest(new { message = "Invalid status." });
            }

            var normalizedNickname = string.IsNullOrWhiteSpace(nickname)
                ? null
                : string.Join(" ", nickname.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

            var sessions = await _adminService.GetSessionsAsync(status, Math.Clamp(limit, 1, 500), normalizedNickname);
            return Ok(sessions.Select(s => new
            {
                id = s.Id,
                title = s.Title,
                status = s.Status,
                startDatetime = s.StartDatetime,
                endDatetime = s.EndDatetime,
                streamerNickname = s.StreamerNickname,
                createdAt = s.CreatedAt
            }));
        }

        [HttpGet("live-hours/streamers")]
        public async Task<IActionResult> GetLiveHoursOverview([FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to)
        {
            if (!from.HasValue || !to.HasValue)
            {
                return BadRequest(new { message = "from/to are required." });
            }

            var fromUtc = from.Value.UtcDateTime;
            var toUtc = to.Value.UtcDateTime;

            if (fromUtc >= toUtc)
            {
                return BadRequest(new { message = "Invalid time range." });
            }

            if ((toUtc - fromUtc).TotalDays > 366)
            {
                return BadRequest(new { message = "Time range is too large." });
            }

            var result = await _adminService.GetLiveHoursOverviewAsync(fromUtc, toUtc);
            return Ok(result);
        }

        [HttpGet("live-hours/streamers/{streamerId}")]
        public async Task<IActionResult> GetLiveHoursDetail(string streamerId, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to)
        {
            if (!from.HasValue || !to.HasValue)
            {
                return BadRequest(new { message = "from/to are required." });
            }

            var fromUtc = from.Value.UtcDateTime;
            var toUtc = to.Value.UtcDateTime;

            if (fromUtc >= toUtc)
            {
                return BadRequest(new { message = "Invalid time range." });
            }

            if ((toUtc - fromUtc).TotalDays > 366)
            {
                return BadRequest(new { message = "Time range is too large." });
            }

            var result = await _adminService.GetLiveHoursDetailAsync(streamerId, fromUtc, toUtc);
            if (result == null)
            {
                return NotFound(new { message = "Streamer not found." });
            }

            return Ok(result);
        }

        [HttpDelete("streamers/{id}")]
        public async Task<IActionResult> DeleteStreamer(string id)
        {
            var result = await _adminService.DeleteStreamerAsync(id);
            if (!result)
            {
                return NotFound(new { message = "Streamer not found." });
            }

            return Ok(new { message = "Streamer deleted." });
        }

        [HttpGet("tracking")]
        public async Task<IActionResult> GetTrackingData([FromQuery] int days = 7)
        {
            if (days < 1 || days > 30)
            {
                return BadRequest(new { message = "days must be between 1 and 30." });
            }

            return Ok(await _adminService.GetTrackingDataAsync(days));
        }
    }
}
