using System.Threading.Tasks;
using MainApp.Application.Services;
using MainApp.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/leagues")]
    public class LeaguesController : ControllerBase
    {
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly LeagueService _leagueService;
        private readonly TopScorerService _topScorerService;
        private readonly StandingService _standingService;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IRedisCacheService _redisCache;

        public LeaguesController(
            LeagueService leagueService,
            TopScorerService topScorerService,
            StandingService standingService,
            IFixtureRepository fixtureRepository,
            IRedisCacheService redisCache)
        {
            _leagueService = leagueService;
            _topScorerService = topScorerService;
            _standingService = standingService;
            _fixtureRepository = fixtureRepository;
            _redisCache = redisCache;
        }

        [HttpGet]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetAllLeagues()
        {
            var leagues = await _leagueService.GetAllAsync();
            return Ok(leagues);
        }

        [HttpGet("available")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetAvailableLeagues()
        {
            var leagues = await _leagueService.GetAvailableLeaguesAsync();
            return Ok(leagues);
        }

        [HttpGet("{id}")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetLeagueById(int id)
        {
            var league = await _leagueService.GetByIdAsync(id);
            if (league == null) return NotFound();
            return Ok(league);
        }

        [HttpGet("{id}/topscorers")]
        [ResponseCache(Duration = 120, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTopScorers(int id, [FromQuery] int season)
        {
            if (season == 0) return BadRequest("Please provide a season");

            // Option A: hide top scorers until at least one match has finished (avoids "qualifier" data from API-Football).
            var finishedCount = await _fixtureRepository.CountFinishedByLeagueAndSeasonAsync(id, season);
            if (finishedCount == 0)
            {
                return Ok(new MainApp.Domain.Entities.TopScorer
                {
                    LeagueId = id,
                    Season = season,
                    Scorers = new List<MainApp.Domain.Entities.PlayerScorer>()
                });
            }

            var topScorers = await _topScorerService.GetByLeagueAndSeasonAsync(id, season);
            if (topScorers == null) 
            {
                // Return an empty result instead of 404 so the frontend does not log a red console error
                return Ok(new MainApp.Domain.Entities.TopScorer 
                { 
                    LeagueId = id, 
                    Season = season, 
                    Scorers = new System.Collections.Generic.List<MainApp.Domain.Entities.PlayerScorer>() 
                });
            }
            
            return Ok(topScorers);
        }

        [HttpGet("{id}/hub")]
        public async Task<IActionResult> GetLeagueHub(int id, [FromQuery] int season)
        {
            if (season == 0) return BadRequest("Please provide a season");

            // If no match has finished yet, treat the season as "not kicked off" for the top-scorers display.
            var finishedCount = await _fixtureRepository.CountFinishedByLeagueAndSeasonAsync(id, season);
            var hasFinishedMatch = finishedCount > 0;

            var version = await _redisCache.GetLongAsync($"v:league-season:{id}:{season}");
            var etag = $"\"{version}\"";
            if (Request.Headers.TryGetValue("If-None-Match", out var inm) && inm.ToString() == etag)
            {
                return StatusCode(304);
            }

            var currentSeason = System.DateTime.UtcNow.Year;
            if (season >= currentSeason - 1)
            {
                var cacheControl = new CacheControlHeaderValue
                {
                    Public = true,
                    MaxAge = System.TimeSpan.FromSeconds(1)
                };
                cacheControl.Extensions.Add(new NameValueHeaderValue("stale-while-revalidate", "300"));
                Response.GetTypedHeaders().CacheControl = cacheControl;
            }
            else
            {
                var cacheControl = new CacheControlHeaderValue
                {
                    Public = true,
                    MaxAge = System.TimeSpan.FromSeconds(1)
                };
                cacheControl.Extensions.Add(new NameValueHeaderValue("stale-while-revalidate", "3600"));
                Response.GetTypedHeaders().CacheControl = cacheControl;
            }

            Response.Headers.ETag = etag;
            Response.Headers["X-Standings-Version"] = version.ToString();

            var ttl = season >= currentSeason - 1 ? System.TimeSpan.FromSeconds(60) : System.TimeSpan.FromMinutes(10);
            // Include the kickoff flag so an old cache entry with "qualifier top scorers" is never returned.
            var cacheKey = $"leaguehub:{id}:{season}:kickoff:{(hasFinishedMatch ? 1 : 0)}:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                return Content(cached, "application/json");
            }

            var leagueTask = _leagueService.GetByIdAsync(id);
            var standingsTask = _standingService.GetByLeagueAndSeasonAsync(id, season);
            var topScorersTask = hasFinishedMatch
                ? _topScorerService.GetByLeagueAndSeasonAsync(id, season)
                : Task.FromResult(new MainApp.Domain.Entities.TopScorer
                {
                    LeagueId = id,
                    Season = season,
                    Scorers = new List<MainApp.Domain.Entities.PlayerScorer>()
                });
            var finalResultsTask = _standingService.GetFinalResultsAsync(id, season);

            await Task.WhenAll(leagueTask, standingsTask, topScorersTask, finalResultsTask);

            var league = await leagueTask;
            if (league == null) return NotFound();

            var response = new
            {
                league,
                standings = await standingsTask,
                topScorers = await topScorersTask,
                finalResults = await finalResultsTask
            };

            var json = JsonSerializer.Serialize(response, JsonSerializeOptions);
            await _redisCache.SetStringAsync(cacheKey, json, ttl);
            return Content(json, "application/json");
        }
    }
}
