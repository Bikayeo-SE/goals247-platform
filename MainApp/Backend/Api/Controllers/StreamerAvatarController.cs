using MainApp.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/livestream/streamers")]
    public sealed class StreamerAvatarController : ControllerBase
    {
        private readonly IStreamerPortalUserRepository _users;
        private readonly ILiveRoomRepository _liveRooms;

        public StreamerAvatarController(IStreamerPortalUserRepository users, ILiveRoomRepository liveRooms)
        {
            _users = users;
            _liveRooms = liveRooms;
        }

        [HttpGet("{streamerId}/avatar")]
        public async Task<IActionResult> GetAvatar(string streamerId)
        {
            var avatar = await _users.GetAvatarAsync(streamerId);
            if (avatar == null)
            {
                return NotFound();
            }

            Response.Headers.CacheControl = "public,max-age=3600";
            return File(avatar.Data, avatar.ContentType);
        }

        [HttpGet("thumbnails/{roomId}")]
        public async Task<IActionResult> GetThumbnail(string roomId)
        {
            var room = await _liveRooms.GetByIdAsync(roomId);
            if (room?.ThumbnailData == null)
            {
                return NotFound();
            }

            Response.Headers.CacheControl = "public,max-age=3600";
            return File(room.ThumbnailData, room.ThumbnailContentType ?? "image/jpeg");
        }
    }
}

