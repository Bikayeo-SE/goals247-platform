using System.Threading.Tasks;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/players")]
    public class PlayersController : ControllerBase
    {
        private readonly PlayerService _playerService;

        public PlayersController(PlayerService playerService)
        {
            _playerService = playerService;
        }

        [HttpGet]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetPlayers([FromQuery] int? teamId, [FromQuery] int? season, [FromQuery] string? query, [FromQuery] int limit = 50, [FromQuery] int skip = 0)
        {
            var searchedPlayers = await _playerService.SearchAsync(query ?? string.Empty, teamId, season, limit, skip);
            return Ok(searchedPlayers);
        }

        [HttpGet("{id}")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetPlayerById(int id)
        {
            var player = await _playerService.GetByIdAsync(id);
            if (player == null) return NotFound();
            return Ok(player);
        }
    }
}
