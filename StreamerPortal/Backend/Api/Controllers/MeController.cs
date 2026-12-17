using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [Route("api/me")]
    [ApiController]
    [Authorize]
    public class MeController : ControllerBase
    {
        private readonly IStreamerService _streamerService;
        private readonly IUserRepository _userRepository;
        private const long MaxAvatarBytes = 1_048_576;

        public class UpdateProfileRequest
        {
            public string Name { get; set; } = null!;
            public string Nickname { get; set; } = null!;
            public DateTime Birthday { get; set; }
            public string Email { get; set; } = null!;
        }

        public MeController(IStreamerService streamerService, IUserRepository userRepository)
        {
            _streamerService = streamerService;
            _userRepository = userRepository;
        }

        [HttpGet]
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

        [HttpPut("avatar")]
        [RequestSizeLimit(MaxAvatarBytes)]
        public async Task<IActionResult> UploadAvatar([FromForm] IFormFile file)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            if (file == null || file.Length <= 0 || file.Length > MaxAvatarBytes)
            {
                return BadRequest(new { message = "Invalid avatar file." });
            }

            var contentType = (file.ContentType ?? string.Empty).Trim().ToLowerInvariant();
            if (contentType != "image/png" && contentType != "image/jpeg" && contentType != "image/webp")
            {
                return BadRequest(new { message = "Only PNG, JPG, and WebP are supported." });
            }

            await using var ms = new System.IO.MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            if (!IsAllowedImage(bytes, contentType))
            {
                return BadRequest(new { message = "Invalid image content." });
            }

            var updatedAt = DateTime.UtcNow;
            var updated = await _userRepository.UpdateAvatarAsync(userId, bytes, contentType, updatedAt);
            if (!updated)
            {
                return NotFound(new { message = "User not found." });
            }

            return Ok(new
            {
                avatarUpdatedAt = updatedAt,
                avatarUrl = $"/api/users/{userId}/avatar?v={updatedAt.Ticks}"
            });
        }

        [HttpDelete("avatar")]
        public async Task<IActionResult> DeleteAvatar()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var deleted = await _userRepository.DeleteAvatarAsync(userId);
            if (!deleted)
            {
                return NotFound(new { message = "User not found." });
            }

            return Ok(new { message = "Avatar deleted." });
        }

        private static bool IsAllowedImage(byte[] bytes, string contentType)
        {
            if (bytes.Length < 12) return false;
            if (contentType == "image/png")
            {
                return bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
                       bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;
            }
            if (contentType == "image/jpeg")
            {
                return bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[^2] == 0xFF && bytes[^1] == 0xD9;
            }
            if (contentType == "image/webp")
            {
                return bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                       bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;
            }
            return false;
        }
    }
}
