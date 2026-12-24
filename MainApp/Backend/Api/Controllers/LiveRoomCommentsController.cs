using System;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/livestream/rooms/{roomId}/comments")]
    public class LiveRoomCommentsController : ControllerBase
    {
        private readonly ILiveRoomCommentRepository _comments;

        public LiveRoomCommentsController(ILiveRoomCommentRepository comments)
        {
            _comments = comments;
        }

        [HttpGet]
        public async Task<IActionResult> GetLatest(string roomId, [FromQuery] int limit = 50, [FromQuery] string? beforeUtc = null)
        {
            DateTime? before = null;
            if (!string.IsNullOrWhiteSpace(beforeUtc) && DateTime.TryParse(beforeUtc, out var parsed))
            {
                before = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            }

            var items = await _comments.GetLatestByRoomAsync(roomId, limit, before);
            var result = items
                .Select(c => new CommentDto
                {
                    Id = c.Id,
                    RoomId = c.RoomId,
                    UserId = c.UserId,
                    Username = c.Username,
                    Name = c.Name,
                    Content = c.Content,
                    CreatedAtUtc = c.CreatedAtUtc
                })
                .Reverse()
                .ToList();

            return Ok(result);
        }
    }
}

