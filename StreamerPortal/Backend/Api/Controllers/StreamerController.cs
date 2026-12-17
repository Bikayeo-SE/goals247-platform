using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Streamer")]
    public class StreamerController : ControllerBase
    {
        private readonly IStreamerService _streamerService;

        public class CreateLiveStreamRequest
        {
            public string Title { get; set; } = null!;
            public int? FixtureId { get; set; }
            public string? ThumbnailBase64 { get; set; }
        }

        public class UpdateProfileRequest
        {
            public string Name { get; set; } = null!;
            public string Nickname { get; set; } = null!;
            public DateTime Birthday { get; set; }
            public string Email { get; set; } = null!;
        }

        public StreamerController(IStreamerService streamerService)
        {
            _streamerService = streamerService;
        }

        [HttpGet("me")]
        public async Task<IActionResult> GetMe()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            try
            {
                var result = await _streamerService.GetMyProfileAsync(userId);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            if (request == null ||
                string.IsNullOrWhiteSpace(request.Name) ||
                string.IsNullOrWhiteSpace(request.Nickname) ||
                string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new { message = "Profile fields are required." });
            }

            try
            {
                var result = await _streamerService.UpdateMyProfileAsync(
                    userId,
                    request.Name,
                    request.Nickname,
                    request.Birthday,
                    request.Email);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPost("live/create")]
        public async Task<IActionResult> CreateLiveStream([FromBody] CreateLiveStreamRequest request)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Title))
            {
                return BadRequest(new { message = "Title is required." });
            }

            try
            {
                var result = await _streamerService.CreateLiveStreamAsync(
                    userId,
                    request.Title.Trim(),
                    request.FixtureId,
                    request.ThumbnailBase64);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("live")]
        public async Task<IActionResult> GetMyLiveSessions()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var sessions = await _streamerService.GetMySessionsAsync(userId);
            return Ok(sessions);
        }

        [HttpGet("fixtures/upcoming")]
        public async Task<IActionResult> GetUpcomingFixtures()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            try
            {
                var fixtures = await _streamerService.GetUpcomingFixturesAsync();
                return Ok(fixtures);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Unable to load upcoming fixtures." });
            }
        }

        [HttpPost("live/{sessionId}/thumbnail")]
        public async Task<IActionResult> UploadThumbnail(string sessionId, [FromForm] IFormFile file)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            if (file == null || file.Length == 0)
            {
                return BadRequest(new { message = "File is required." });
            }

            // Validate file size (max 5MB)
            if (file.Length > 5 * 1024 * 1024)
            {
                return BadRequest(new { message = "File size must not exceed 5MB." });
            }

            // Validate file type
            var allowedTypes = new[] { "image/jpeg", "image/png" };
            if (!allowedTypes.Contains(file.ContentType))
            {
                return BadRequest(new { message = "Only JPEG and PNG images are allowed." });
            }

            try
            {
                using (var memoryStream = new System.IO.MemoryStream())
                {
                    await file.CopyToAsync(memoryStream);
                    var result = await _streamerService.UpdateSessionThumbnailAsync(userId, sessionId, memoryStream.ToArray(), file.ContentType);
                    return Ok(new { success = true, message = "Thumbnail uploaded successfully.", url = $"/api/livestream/streamers/thumbnails/{sessionId}" });
                }
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An error occurred while uploading the thumbnail." });
            }
        }
    }
}
