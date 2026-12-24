using System.Threading.Tasks;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/standings")]
    public class StandingsController : ControllerBase
    {
        private readonly StandingService _standingService;

        public StandingsController(StandingService standingService)
        {
            _standingService = standingService;
        }

        [HttpGet]
        [ResponseCache(Duration = 120, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetStandings([FromQuery] int leagueId, [FromQuery] int season)
        {
            if (leagueId == 0 || season == 0) return BadRequest("LeagueId and Season are required.");
            
            var standing = await _standingService.GetByLeagueAndSeasonAsync(leagueId, season);
            if (standing == null) return NotFound();
            return Ok(standing);
        }

        [HttpGet("final-results")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetFinalResults([FromQuery] int leagueId, [FromQuery] int season)
        {
            if (leagueId == 0 || season == 0) return BadRequest("LeagueId and Season are required.");

            var results = (await _standingService.GetFinalResultsAsync(leagueId, season)).ToList();
            if (results.Count == 0) return NotFound();
            return Ok(results);
        }
    }
}
