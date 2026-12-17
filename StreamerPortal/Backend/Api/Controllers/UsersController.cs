using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [Route("api/users")]
    [ApiController]
    public class UsersController : ControllerBase
    {
        private readonly IUserRepository _userRepository;

        public UsersController(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }

        [HttpGet("{id}/avatar")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAvatar(string id)
        {
            var (data, contentType, updatedAt) = await _userRepository.GetAvatarAsync(id);
            if (data == null || data.Length == 0 || string.IsNullOrWhiteSpace(contentType) || !updatedAt.HasValue)
            {
                return NotFound();
            }

            Response.Headers.CacheControl = "public,max-age=3600";
            return File(data, contentType);
        }
    }
}

