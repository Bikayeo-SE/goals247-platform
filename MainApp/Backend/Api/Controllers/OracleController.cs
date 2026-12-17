using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using MainApp.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/oracle")]
    public sealed class OracleController : ControllerBase
    {
        private const string CacheKey = "oracle:next24h";
        private const string FixtureCacheKeyPrefix = "oracle:fixture:";
        private static readonly JsonSerializerOptions DeserializerOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly IRedisCacheService _cache;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IMatchPredictionRepository _predictionRepository;
        private readonly IMatchOddsRepository _oddsRepository;
        private readonly IApiFootballClient _apiClient;
        private readonly ILeagueRepository _leagueRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly ILeagueSeasonRepository _leagueSeasonRepository;
        private readonly OracleInferenceService _inferenceService;

        public OracleController(
            IRedisCacheService cache,
            IFixtureRepository fixtureRepository,
            IMatchPredictionRepository predictionRepository,
            IMatchOddsRepository oddsRepository,
            IApiFootballClient apiClient,
            ILeagueRepository leagueRepository,
            ITeamRepository teamRepository,
            ILeagueSeasonRepository leagueSeasonRepository,
            OracleInferenceService inferenceService)
        {
            _cache = cache;
            _fixtureRepository = fixtureRepository;
            _predictionRepository = predictionRepository;
            _oddsRepository = oddsRepository;
            _apiClient = apiClient;
            _leagueRepository = leagueRepository;
            _teamRepository = teamRepository;
            _leagueSeasonRepository = leagueSeasonRepository;
            _inferenceService = inferenceService;
        }

        [HttpGet("next-24h")]
        [ResponseCache(Duration = 30, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetNext24h()
        {
            var cached = await _cache.GetStringAsync(CacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<OracleNext24hDto>(cached, DeserializerOptions);
                if (deserialized != null)
                {
                    return Ok(deserialized);
                }
            }

            var nowUtc = DateTime.UtcNow;
            var endUtc = nowUtc.AddHours(24);

            // Only show fixtures from leagues that have been fully crawled
            var readyLeagueIds = await _leagueSeasonRepository.GetReadyLeagueIdsAsync();

            var fixtures = (await _fixtureRepository.GetByDateRangeAsync(nowUtc, endUtc))
                .Where(f => f.Date >= nowUtc)
                .Where(f => readyLeagueIds.Contains(f.LeagueId))
                .OrderBy(f => f.Date)
                .ToList();

            // Batch fetch all related data in parallel instead of N+1 queries
            var fixtureIds = fixtures.Select(f => f.Id).ToList();
            var leagueIds = fixtures.Select(f => f.LeagueId).Distinct().ToList();
            var teamIds = fixtures
                .SelectMany(f => new[] { f.HomeTeamId, f.AwayTeamId })
                .Distinct()
                .ToList();

            var leaguesTask = _leagueRepository.GetByIdsAsync(leagueIds);
            var teamsTask = _teamRepository.GetByIdsAsync(teamIds);
            var predictionsTask = _predictionRepository.GetByFixtureIdsAsync(fixtureIds);
            var oddsTask = _oddsRepository.GetByFixtureIdsAsync(fixtureIds);
            await Task.WhenAll(leaguesTask, teamsTask, predictionsTask, oddsTask);

            var leagues = (await leaguesTask).ToDictionary(x => x.Id, x => x);
            var teams = (await teamsTask).ToDictionary(x => x.Id, x => x);
            var predictionsDict = (await predictionsTask).ToDictionary(x => x.FixtureId, x => x);
            var oddsDict = (await oddsTask).ToDictionary(x => x.FixtureId, x => x);

            var items = new List<OraclePredictionItemDto>(fixtures.Count);

            foreach (var fixture in fixtures)
            {
                predictionsDict.TryGetValue(fixture.Id, out var prediction);
                oddsDict.TryGetValue(fixture.Id, out var odds);
                var inferenceInput = prediction == null ? null : new PredictionFullDto { FixtureId = fixture.Id, Predictions = prediction };
                var inferred = _inferenceService.Infer(inferenceInput, odds);

                var league = leagues.TryGetValue(fixture.LeagueId, out var l) ? l : null;
                var homeTeam = teams.TryGetValue(fixture.HomeTeamId, out var ht) ? ht : null;
                var awayTeam = teams.TryGetValue(fixture.AwayTeamId, out var at) ? at : null;

                var ftTop = inferred.Scores.FullTime.FirstOrDefault();
                var predictedFtHome = ftTop != null ? ftTop.Home : OraclePredictionHelpers.ParsePredictedScore(prediction?.Goals?.Home);
                var predictedFtAway = ftTop != null ? ftTop.Away : OraclePredictionHelpers.ParsePredictedScore(prediction?.Goals?.Away);

                var max = Math.Max(inferred.Consensus.Home, Math.Max(inferred.Consensus.Draw, inferred.Consensus.Away));
                var inferredWinner = inferred.Consensus.Draw == max
                    ? "Draw"
                    : inferred.Consensus.Home == max
                        ? (homeTeam?.Name ?? string.Empty)
                        : (awayTeam?.Name ?? string.Empty);

                items.Add(new OraclePredictionItemDto
                {
                    FixtureId = fixture.Id,
                    KickoffUtc = fixture.Date,
                    LeagueId = fixture.LeagueId,
                    LeagueName = league?.Name ?? string.Empty,
                    LeagueLogo = league?.Logo ?? string.Empty,
                    Season = fixture.Season,
                    Round = fixture.Round,
                    HomeTeamId = fixture.HomeTeamId,
                    HomeTeamName = homeTeam?.Name ?? fixture.HomeTeamId.ToString(CultureInfo.InvariantCulture),
                    HomeTeamLogo = homeTeam?.Logo ?? string.Empty,
                    AwayTeamId = fixture.AwayTeamId,
                    AwayTeamName = awayTeam?.Name ?? fixture.AwayTeamId.ToString(CultureInfo.InvariantCulture),
                    AwayTeamLogo = awayTeam?.Logo ?? string.Empty,
                    PredictedWinner = string.IsNullOrWhiteSpace(prediction?.Winner?.Name) ? inferredWinner : prediction!.Winner!.Name,
                    WinOrDraw = prediction?.WinOrDraw,
                    PredictedFullTimeHome = predictedFtHome,
                    PredictedFullTimeAway = predictedFtAway,
                    Advice = prediction?.Advice,
                    Percent = prediction == null ? null : new OraclePredictionPercentDto
                    {
                        Home = prediction.Percent?.Home,
                        Draw = prediction.Percent?.Draw,
                        Away = prediction.Percent?.Away
                    },
                    Consensus = new OracleConsensusDto
                    {
                        Home = inferred.Consensus.Home,
                        Draw = inferred.Consensus.Draw,
                        Away = inferred.Consensus.Away,
                        ConfidenceScore = inferred.Consensus.ConfidenceScore,
                        ConfidenceLabel = inferred.Consensus.ConfidenceLabel,
                        Sources = inferred.Consensus.Sources
                    },
                    PredictedFtScore = ftTop == null ? null : new OracleScorelineDto
                    {
                        Home = ftTop.Home,
                        Away = ftTop.Away,
                        Probability = ftTop.Probability,
                        Source = ftTop.Source
                    }
                });
            }

            var dto = new OracleNext24hDto
            {
                GeneratedAtUtc = nowUtc,
                WindowStartUtc = nowUtc,
                WindowEndUtc = endUtc,
                RefreshedAtUtc = null,
                Items = items
            };

            var serialized = JsonSerializer.Serialize(dto, SerializerOptions);
            await _cache.SetStringAsync(CacheKey, serialized, TimeSpan.FromMinutes(1));

            return Ok(dto);
        }

        [HttpGet("fixtures/{fixtureId:int}")]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetFixtureDetail(int fixtureId)
        {
            var cacheKey = $"{FixtureCacheKeyPrefix}{fixtureId}";
            var cached = await _cache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<OracleFixtureDetailDto>(cached, DeserializerOptions);
                if (deserialized != null)
                {
                    return Ok(deserialized);
                }
            }

            var fixture = await _fixtureRepository.GetByIdAsync(fixtureId);
            if (fixture == null) return NotFound();

            // Fetch all independent data in parallel
            var leagueTask = _leagueRepository.GetByIdAsync(fixture.LeagueId);
            var homeTeamTask = _teamRepository.GetByIdAsync(fixture.HomeTeamId);
            var awayTeamTask = _teamRepository.GetByIdAsync(fixture.AwayTeamId);
            var predictionTask = _apiClient.GetPredictionFullAsync(fixtureId, HttpContext.RequestAborted);
            var oddsTask = _apiClient.GetOddsAsync(fixtureId, HttpContext.RequestAborted);
            await Task.WhenAll(leagueTask, homeTeamTask, awayTeamTask, predictionTask, oddsTask);

            var league = await leagueTask;
            var homeTeam = await homeTeamTask;
            var awayTeam = await awayTeamTask;
            var predictionFull = await predictionTask;
            var odds = await oddsTask;

            var inferred = _inferenceService.Infer(predictionFull, odds);

            var ftTop = inferred.Scores.FullTime.FirstOrDefault();
            var fallbackFtHome = OraclePredictionHelpers.ParsePredictedScore(predictionFull?.Predictions?.Goals?.Home);
            var fallbackFtAway = OraclePredictionHelpers.ParsePredictedScore(predictionFull?.Predictions?.Goals?.Away);

            var overview = new OraclePredictionItemDto
            {
                FixtureId = fixture.Id,
                KickoffUtc = fixture.Date,
                LeagueId = fixture.LeagueId,
                LeagueName = league?.Name ?? string.Empty,
                LeagueLogo = league?.Logo ?? string.Empty,
                Season = fixture.Season,
                Round = fixture.Round,
                HomeTeamId = fixture.HomeTeamId,
                HomeTeamName = homeTeam?.Name ?? fixture.HomeTeamId.ToString(CultureInfo.InvariantCulture),
                HomeTeamLogo = homeTeam?.Logo ?? string.Empty,
                AwayTeamId = fixture.AwayTeamId,
                AwayTeamName = awayTeam?.Name ?? fixture.AwayTeamId.ToString(CultureInfo.InvariantCulture),
                AwayTeamLogo = awayTeam?.Logo ?? string.Empty,
                PredictedWinner = predictionFull?.Predictions?.Winner?.Name ?? string.Empty,
                WinOrDraw = predictionFull?.Predictions?.WinOrDraw,
                PredictedFullTimeHome = ftTop?.Home ?? fallbackFtHome,
                PredictedFullTimeAway = ftTop?.Away ?? fallbackFtAway,
                Advice = predictionFull?.Predictions?.Advice,
                Percent = predictionFull?.Predictions == null ? null : new OraclePredictionPercentDto
                {
                    Home = predictionFull.Predictions.Percent?.Home,
                    Draw = predictionFull.Predictions.Percent?.Draw,
                    Away = predictionFull.Predictions.Percent?.Away
                },
                Consensus = new OracleConsensusDto
                {
                    Home = inferred.Consensus.Home,
                    Draw = inferred.Consensus.Draw,
                    Away = inferred.Consensus.Away,
                    ConfidenceScore = inferred.Consensus.ConfidenceScore,
                    ConfidenceLabel = inferred.Consensus.ConfidenceLabel,
                    Sources = inferred.Consensus.Sources
                },
                PredictedFtScore = ftTop == null ? null : new OracleScorelineDto
                {
                    Home = ftTop.Home,
                    Away = ftTop.Away,
                    Probability = ftTop.Probability,
                    Source = ftTop.Source
                }
            };

            var detail = new OracleFixtureDetailDto
            {
                GeneratedAtUtc = DateTime.UtcNow,
                RefreshedAtUtc = DateTime.UtcNow,
                Overview = overview,
                Consensus = overview.Consensus ?? new OracleConsensusDto(),
                Scores = new OracleScorePredictionsDto
                {
                    FullTime = inferred.Scores.FullTime.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList(),
                    HalfTime = inferred.Scores.HalfTime.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList(),
                    SecondHalf = inferred.Scores.SecondHalf.Select(x => new OracleScorelineDto { Home = x.Home, Away = x.Away, Probability = x.Probability, Source = x.Source }).ToList()
                },
                PredictionFull = predictionFull,
                Odds = odds == null ? null : new OracleOddsExcerptDto
                {
                    BookmakersCount = odds.Bookmakers?.Count ?? 0,
                    Update = odds.Update,
                    MarketsAvailable = (odds.Bookmakers ?? new List<Bookmaker>())
                        .SelectMany(b => b.Bets ?? new List<Bet>())
                        .Select(b => b.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                        .ToList(),
                    MarketsUsed = new List<string> { "Match Winner", "Exact Score", "Correct Score - First Half", "Correct Score - Second Half" }
                }
            };

            var serialized = JsonSerializer.Serialize(detail, SerializerOptions);
            await _cache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(5));

            return Ok(detail);
        }
    }
}
