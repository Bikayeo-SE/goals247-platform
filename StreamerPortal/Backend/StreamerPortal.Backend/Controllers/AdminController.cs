using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using StreamerPortal.Backend.Data;
using StreamerPortal.Backend.Models;
using BCrypt.Net;

namespace StreamerPortal.Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly MongoDbContext _context;

        public AdminController(MongoDbContext context)
        {
            _context = context;
        }

        public class CreateStreamerRequest
        {
            public string Username { get; set; } = null!;
            public string Password { get; set; } = null!;
        }

        [HttpGet("streamers")]
        public async Task<IActionResult> GetStreamers()
        {
            var streamers = await _context.Users.Find(u => u.Role == "Streamer").ToListAsync();
            return Ok(streamers.Select(s => new { s.Id, s.Username }));
        }

        [HttpPost("streamers")]
        public async Task<IActionResult> CreateStreamer([FromBody] CreateStreamerRequest request)
        {
            var existingUser = await _context.Users.Find(u => u.Username == request.Username).FirstOrDefaultAsync();
            if (existingUser != null)
            {
                return BadRequest(new { message = "Username already exists." });
            }

            var user = new User
            {
                Username = request.Username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                Role = "Streamer"
            };

            await _context.Users.InsertOneAsync(user);
            return Ok(new { user.Id, user.Username });
        }

        [HttpDelete("streamers/{id}")]
        public async Task<IActionResult> DeleteStreamer(string id)
        {
            var result = await _context.Users.DeleteOneAsync(u => u.Id == id && u.Role == "Streamer");
            if (result.DeletedCount == 0)
            {
                return NotFound(new { message = "Streamer not found." });
            }

            return Ok(new { message = "Streamer deleted." });
        }

        [HttpGet("tracking")]
        public IActionResult GetTrackingData()
        {
            // Dummy tracking data
            var data = new
            {
                ActiveStreams = 12,
                TotalViewers = 1500,
                BandwidthUsage = "450 Mbps",
                RecentEvents = new[]
                {
                    new { Event = "Stream Started", User = "streamer1", Time = DateTime.UtcNow.AddMinutes(-10) },
                    new { Event = "Stream Ended", User = "streamer2", Time = DateTime.UtcNow.AddMinutes(-20) }
                }
            };

            return Ok(data);
        }
    }
}
