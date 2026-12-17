using System.Threading.Tasks;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/teams")]
    public class TeamsController : ControllerBase
    {
        private readonly TeamService _teamService;
        private readonly PlayerService _playerService;
        private readonly FixtureService _fixtureService;
        private readonly StandingService _standingService;
        private readonly CoachService _coachService;

        public TeamsController(
            TeamService teamService, 
            PlayerService playerService, 
            FixtureService fixtureService, 
            StandingService standingService,
            CoachService coachService)
        {
            _teamService = teamService;
            _playerService = playerService;
            _fixtureService = fixtureService;
            _standingService = standingService;
            _coachService = coachService;
        }

        [HttpGet]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeams([FromQuery] int? leagueId, [FromQuery] int? season, [FromQuery] string? query, [FromQuery] int limit = 50, [FromQuery] int skip = 0)
        {
            var teams = await _teamService.GetAllAsync(leagueId, season, query, limit, skip);
            return Ok(teams);
        }

        [HttpGet("{id}")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeamById(int id)
        {
            var team = await _teamService.GetByIdAsync(id);
            if (team == null) return NotFound();
            return Ok(team);
        }

        [HttpGet("{id}/players")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeamPlayers(int id, [FromQuery] int? season)
        {
            var players = await _playerService.SearchAsync(string.Empty, id, season);
            return Ok(players);
        }

        [HttpGet("{id}/fixtures")]
        [ResponseCache(Duration = 30, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeamFixtures(int id, [FromQuery] int? season, [FromQuery] int? leagueId, [FromQuery] int limit = 50)
        {
            var fixtures = await _fixtureService.GetRecentByTeamIdAsync(id, limit, season, leagueId);
            return Ok(fixtures);
        }

        [HttpGet("{id}/standings")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeamStandings(int id)
        {
            var standings = await _standingService.GetByTeamIdAsync(id);
            return Ok(standings);
        }

        [HttpGet("{id}/coaches")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTeamCoaches(int id)
        {
            var coaches = await _coachService.GetByTeamIdAsync(id);
            return Ok(coaches);
        }
    }
}
