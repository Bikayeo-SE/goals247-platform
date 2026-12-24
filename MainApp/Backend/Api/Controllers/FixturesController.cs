using System;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/fixtures")]
    public class FixturesController : ControllerBase
    {
        private readonly FixtureService _fixtureService;
        private readonly IRedisCacheService _redisCache;

        public FixturesController(FixtureService fixtureService, IRedisCacheService redisCache)
        {
            _fixtureService = fixtureService;
            _redisCache = redisCache;
        }

        private void SetEtagCacheHeaders(string etag, int staleWhileRevalidateSeconds)
        {
            Response.Headers.ETag = etag;
            var cacheControl = new CacheControlHeaderValue
            {
                Public = true,
                MaxAge = TimeSpan.FromSeconds(1)
            };
            cacheControl.Extensions.Add(new NameValueHeaderValue("stale-while-revalidate", staleWhileRevalidateSeconds.ToString()));
            Response.GetTypedHeaders().CacheControl = cacheControl;
        }

        [HttpGet]
        [ResponseCache(Duration = 15, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetFixtures([FromQuery] DateTime? date, [FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] int? leagueId, [FromQuery] int? teamId)
        {
            var fixtures = await _fixtureService.GetFixturesAsync(date, startDate, endDate, leagueId, teamId);
            return Ok(fixtures);
        }

        [HttpGet("next-24h")]
        [ResponseCache(Duration = 15)]
        public async Task<IActionResult> GetNext24HoursMatches()
        {
            var fixtures = await _fixtureService.GetNext24HoursMatchesAsync();
            return Ok(fixtures);
        }

        [HttpGet("live")]
        [ResponseCache(Duration = 5, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetLiveFixtures()
        {
            var fixtures = await _fixtureService.GetLiveFixturesAsync();
            return Ok(fixtures);
        }

        [HttpGet("{id}")]
        [ResponseCache(Duration = 30, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetFixtureById(int id)
        {
            var fixture = await _fixtureService.GetFixtureByIdAsync(id);
            if (fixture == null) return NotFound();
            return Ok(fixture);
        }

        [HttpGet("{id}/details")]
        public async Task<IActionResult> GetMatchDetails(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 30);

            var details = await _fixtureService.GetMatchDetailsAsync(id);
            if (details == null) return NotFound();
            return Ok(details);
        }

        [HttpGet("{id}/events")]
        public async Task<IActionResult> GetMatchEvents(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 30);

            var details = await _fixtureService.GetMatchDetailsAsync(id);
            if (details == null) return NotFound();
            return Ok(details.Events);
        }

        [HttpGet("{id}/lineups")]
        public async Task<IActionResult> GetMatchLineups(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 30);

            var details = await _fixtureService.GetMatchDetailsAsync(id);
            if (details == null) return NotFound();
            return Ok(details.Lineups);
        }

        [HttpGet("{id}/statistics")]
        public async Task<IActionResult> GetMatchStatistics(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 30);

            var details = await _fixtureService.GetMatchDetailsAsync(id);
            if (details == null) return NotFound();
            return Ok(details.Statistics);
        }

        [HttpGet("{id}/predictions")]
        public async Task<IActionResult> GetMatchPredictions(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 60);

            var prediction = await _fixtureService.GetPredictionAsync(id);
            if (prediction == null) return NoContent();
            return Ok(prediction);
        }

        [HttpGet("{id}/odds")]
        public async Task<IActionResult> GetMatchOdds(int id)
        {
            var version = await _redisCache.GetLongAsync($"v:fixture:{id}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 60);

            var odds = await _fixtureService.GetOddsAsync(id);
            if (odds == null) return NoContent();
            return Ok(odds);
        }

        [HttpGet("h2h")]
        public async Task<IActionResult> GetH2H([FromQuery] int team1, [FromQuery] int team2)
        {
            if (team1 == 0 || team2 == 0) return BadRequest("team1 and team2 are required.");

            var a = Math.Min(team1, team2);
            var b = Math.Max(team1, team2);
            var va = await _redisCache.GetLongAsync($"v:team:{a}");
            var vb = await _redisCache.GetLongAsync($"v:team:{b}");
            var etag = $"\"{va}-{vb}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            SetEtagCacheHeaders(etag, 600);

            var h2h = await _fixtureService.GetH2HAsync(team1, team2);
            if (h2h == null) return NotFound();
            return Ok(h2h);
        }
    }
}
