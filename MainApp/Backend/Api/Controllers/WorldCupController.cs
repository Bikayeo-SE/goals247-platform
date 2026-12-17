using System;
using System.Threading.Tasks;
using MainApp.Application.Localization;
using MainApp.Application.Options;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/world-cup")]
    public sealed class WorldCupController : ControllerBase
    {
        private readonly WorldCupService _worldCupService;
        private readonly IOptions<WorldCupOptions> _options;

        public WorldCupController(WorldCupService worldCupService, IOptions<WorldCupOptions> options)
        {
            _worldCupService = worldCupService;
            _options = options;
        }

        [HttpGet("overview")]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetOverview(
            [FromQuery] int? leagueId,
            [FromQuery] int? season,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int fixturesLimit = 200,
            [FromQuery] string? round = null)
        {
            var result = await _worldCupService.GetOverviewAsync(leagueId, season, startDate, endDate, fixturesLimit, round);
            return Ok(result);
        }

        [HttpGet("bracket")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetBracket(
            [FromQuery] int? leagueId,
            [FromQuery] int? season)
        {
            if (!_options.Value.FeatureFlags.Bracket) return NotFound();
            var result = await _worldCupService.GetBracketAsync(leagueId, season);
            return Ok(result);
        }

        [HttpGet("digest")]
        [ResponseCache(Duration = 15, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetDigest(
            [FromQuery] int? leagueId,
            [FromQuery] int? season,
            [FromQuery] int limit = 20,
            [FromQuery] DateTime? before = null)
        {
            if (!_options.Value.FeatureFlags.Digest) return NotFound();
            var result = await _worldCupService.GetDigestAsync(leagueId, season, limit, before);
            return Ok(result);
        }

        [HttpGet("news")]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetNews(
            [FromQuery] int? leagueId,
            [FromQuery] int? season,
            [FromQuery] string? language = null,
            [FromQuery] int limit = 20,
            [FromQuery] DateTime? before = null)
        {
            if (!_options.Value.FeatureFlags.EditorialNews) return NotFound();
            var lang = SupportedLanguages.Normalize(language);
            if (lang == null) return BadRequest(new { Error = "Invalid language." });

            var result = await _worldCupService.GetNewsAsync(lang, leagueId, season, limit, before);
            return Ok(result);
        }
    }
}
