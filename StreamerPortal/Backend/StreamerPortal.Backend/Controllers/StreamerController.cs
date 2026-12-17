using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StreamerPortal.Backend.Data;
using StreamerPortal.Backend.Models;

namespace StreamerPortal.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Streamer")]
    public class StreamerController : ControllerBase
    {
        private readonly MongoDbContext _context;

        public StreamerController(MongoDbContext context)
        {
            _context = context;
        }

        [HttpPost("live/create")]
        public async Task<IActionResult> CreateLiveStream()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var streamKey = Guid.NewGuid().ToString("N");
            var pushUrl = $"rtmp://live.example.com/app/{streamKey}";
            var playUrl = $"https://play.example.com/hls/{streamKey}.m3u8";

            var session = new StreamSession
            {
                StreamerId = userId,
                PushUrl = pushUrl,
                PlayUrl = playUrl,
                Status = "Live",
                CreatedAt = DateTime.UtcNow
            };

            await _context.StreamSessions.InsertOneAsync(session);

            return Ok(new
            {
                session.Id,
                session.PushUrl,
                session.PlayUrl,
                session.Status
            });
        }
    }
}
