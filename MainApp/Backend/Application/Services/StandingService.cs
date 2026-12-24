using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class StandingService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly IStandingRepository _standingRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IMatchDetailsRepository _matchDetailsRepository;
        private readonly IApiFootballClient _apiFootballClient;
        private readonly IRedisCacheService _redisCache;

        public StandingService(
            IStandingRepository standingRepository,
            ITeamRepository teamRepository,
            IFixtureRepository fixtureRepository,
            IMatchDetailsRepository matchDetailsRepository,
            IApiFootballClient apiFootballClient,
            IRedisCacheService redisCache)
        {
            _standingRepository = standingRepository;
            _teamRepository = teamRepository;
            _fixtureRepository = fixtureRepository;
            _matchDetailsRepository = matchDetailsRepository;
            _apiFootballClient = apiFootballClient;
            _redisCache = redisCache;
        }

        public async Task<Standing> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            var missKey = $"standings:miss:{leagueId}:{season}";
            var miss = await _redisCache.GetStringAsync(missKey);
            if (!string.IsNullOrWhiteSpace(miss))
            {
                return new Standing { Id = $"{leagueId}_{season}", LeagueId = leagueId, Season = season };
            }

            var standing = await _standingRepository.GetByLeagueAndSeasonAsync(leagueId, season);
            if (standing == null)
            {
                standing = await _apiFootballClient.GetStandingsAsync(leagueId, season);
                if (standing != null)
                {
                    await _standingRepository.UpsertAsync(standing);
                    await _redisCache.IncrementAsync($"v:league-season:{leagueId}:{season}");
                }
                else
                {
                    await _redisCache.SetStringAsync(missKey, "1", TimeSpan.FromMinutes(10));
                    return new Standing { Id = $"{leagueId}_{season}", LeagueId = leagueId, Season = season };
                }
            }

            if (standing != null && standing.Rankings != null && standing.Rankings.Any())
            {
                var teamIds = standing.Rankings.Select(r => r.TeamId).Distinct().ToList();
                var teams = await _teamRepository.GetByIdsAsync(teamIds);
                var teamDict = teams.ToDictionary(t => t.Id);

                foreach (var rank in standing.Rankings)
                {
                    if (teamDict.TryGetValue(rank.TeamId, out var team))
                    {
                        rank.TeamName = team.Name;
                    }
                }
            }
            return standing ?? new Standing();
        }

        public async Task<IEnumerable<FinalResultDto>> GetFinalResultsAsync(int leagueId, int season)
        {
            var version = await _redisCache.GetLongAsync($"v:league-season:{leagueId}:{season}");
            var cacheKey = $"standings:final-results:{leagueId}:{season}:v{version}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<FinalResultDto>>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var results = new List<(int Rank, int TeamId)>();

            var finalTask = _fixtureRepository.GetLatestFinishedByRoundRegexAsync(
                leagueId,
                season,
                "final",
                "(3rd|third|semi|quarter|8th|round of 16|round of 32)");

            var thirdPlaceTask = _fixtureRepository.GetLatestFinishedByRoundRegexAsync(
                leagueId,
                season,
                "(3rd|third)");

            await Task.WhenAll(finalTask, thirdPlaceTask);

            var final = await finalTask;

            if (final != null)
            {
                var finalOutcome = await ResolveOutcomeAsync(final);
                if (finalOutcome.WinnerId.HasValue && finalOutcome.LoserId.HasValue)
                {
                    results.Add((1, finalOutcome.WinnerId.Value));
                    results.Add((2, finalOutcome.LoserId.Value));
                }

                var thirdPlace = await thirdPlaceTask;

                if (thirdPlace != null)
                {
                    var thirdOutcome = await ResolveOutcomeAsync(thirdPlace);
                    if (thirdOutcome.WinnerId.HasValue && thirdOutcome.LoserId.HasValue)
                    {
                        results.Add((3, thirdOutcome.WinnerId.Value));
                        results.Add((4, thirdOutcome.LoserId.Value));
                    }
                }
            }

            if (results.Count == 0)
            {
                var standing = await GetByLeagueAndSeasonAsync(leagueId, season);
                var rankings = standing.Rankings ?? new List<StandingRank>();
                if (rankings.Count > 0 && !rankings.Any(r => !string.IsNullOrWhiteSpace(r.Group) && r.Group.Contains("group", StringComparison.OrdinalIgnoreCase)))
                {
                    var top4 = rankings
                        .Where(r => r.Rank > 0)
                        .OrderBy(r => r.Rank)
                        .Take(4)
                        .ToList();

                    if (top4.Count > 0)
                    {
                        results.AddRange(top4.Select(r => (r.Rank, r.TeamId)));
                    }
                }
            }

            if (results.Count == 0) return Array.Empty<FinalResultDto>();

            var teamIds = results.Select(x => x.TeamId).Distinct().ToList();
            var teams = await _teamRepository.GetByIdsAsync(teamIds);
            var dict = teams.ToDictionary(t => t.Id, t => t.Name);

            var dto = results
                .OrderBy(x => x.Rank)
                .Select(x => new FinalResultDto
                {
                    Rank = x.Rank,
                    TeamId = x.TeamId,
                    TeamName = dict.TryGetValue(x.TeamId, out var name) ? name : string.Empty
                })
                .ToList();

            var serialized = JsonSerializer.Serialize(dto, JsonSerializeOptions);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(5));

            return dto;
        }

        public async Task<System.Collections.Generic.IEnumerable<Standing>> GetByTeamIdAsync(int teamId)
        {
            var standings = await _standingRepository.GetByTeamIdAsync(teamId);
            
            // Filter out rankings so it only contains the requested team
            foreach (var standing in standings)
            {
                standing.Rankings = standing.Rankings.Where(r => r.TeamId == teamId).ToList();
            }

            return standings ?? Enumerable.Empty<Standing>();
        }

        private static bool ContainsIgnoreCase(string? source, string needle)
        {
            if (string.IsNullOrWhiteSpace(source)) return false;
            return source.Contains(needle, StringComparison.OrdinalIgnoreCase);
        }

        private async Task<(int? WinnerId, int? LoserId)> ResolveOutcomeAsync(Fixture fixture)
        {
            if (fixture.HomeScore.HasValue && fixture.AwayScore.HasValue && fixture.HomeScore.Value != fixture.AwayScore.Value)
            {
                return fixture.HomeScore.Value > fixture.AwayScore.Value
                    ? (fixture.HomeTeamId, fixture.AwayTeamId)
                    : (fixture.AwayTeamId, fixture.HomeTeamId);
            }

            MatchDetails? details = null;
            try
            {
                details = await _matchDetailsRepository.GetByFixtureIdAsync(fixture.Id);
            }
            catch
            {
            }

            if (details?.Score?.Penalty?.Home != null && details.Score.Penalty.Away != null && details.Score.Penalty.Home != details.Score.Penalty.Away)
            {
                return details.Score.Penalty.Home > details.Score.Penalty.Away
                    ? (fixture.HomeTeamId, fixture.AwayTeamId)
                    : (fixture.AwayTeamId, fixture.HomeTeamId);
            }

            return (null, null);
        }
    }
}
