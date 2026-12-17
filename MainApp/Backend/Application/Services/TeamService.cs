using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class TeamDetailDto
    {
        public Team Team { get; set; } = new();
        public Venue Venue { get; set; } = new();
    }

    public class TeamService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly ITeamRepository _teamRepository;
        private readonly IVenueRepository _venueRepository;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IRedisCacheService _redisCache;

        private readonly IApiFootballClient _apiFootballClient;

        public TeamService(ITeamRepository teamRepository, IVenueRepository venueRepository, IFixtureRepository fixtureRepository, IApiFootballClient apiFootballClient, IRedisCacheService redisCache)
        {
            _teamRepository = teamRepository;
            _venueRepository = venueRepository;
            _fixtureRepository = fixtureRepository;
            _apiFootballClient = apiFootballClient;
            _redisCache = redisCache;
        }

        private static Team NormalizeTeam(Team team)
        {
            if (team == null) return new Team();

            team.Name = team.Name ?? string.Empty;
            team.Code = team.Code ?? string.Empty;
            team.Country = team.Country ?? string.Empty;
            team.Logo = team.Logo ?? string.Empty;

            team.Founded ??= 0;
            team.National ??= false;

            return team;
        }

        private static Venue NormalizeVenue(Venue venue)
        {
            if (venue == null) return new Venue();

            venue.Name = venue.Name ?? string.Empty;
            venue.Address = venue.Address ?? string.Empty;
            venue.City = venue.City ?? string.Empty;
            venue.Surface = venue.Surface ?? string.Empty;
            venue.Image = venue.Image ?? string.Empty;

            venue.Capacity ??= 0;

            return venue;
        }

        public async Task<IEnumerable<Team>> GetAllAsync(int? leagueId = null, int? season = null, string? query = null, int limit = 50, int skip = 0)
        {
            limit = Math.Clamp(limit, 1, 100);
            skip = Math.Max(0, skip);
            query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();

            HashSet<int>? validTeamIds = null;
            if (leagueId.HasValue && leagueId.Value > 0)
            {
                validTeamIds = await GetTeamIdsByLeagueCachedAsync(leagueId.Value, season);
            }

            IEnumerable<Team> teams;
            if (validTeamIds != null)
            {
                if (validTeamIds.Count == 0) return Array.Empty<Team>();
                teams = await _teamRepository.GetByIdsAsync(validTeamIds);
            }
            else
            {
                teams = await _teamRepository.GetAllAsync();
            }
            var filtered = teams;

            if (query != null)
            {
                filtered = filtered.Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
            }

            return filtered
                .Select(NormalizeTeam)
                .OrderBy(t => t.Name)
                .Skip(skip)
                .Take(limit)
                .ToList();
        }

        private async Task<HashSet<int>> GetTeamIdsByLeagueCachedAsync(int leagueId, int? season)
        {
            var cacheKey = $"teams:ids:league:{leagueId}:season:{season ?? 0}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<int>>(cached, JsonOptions);
                if (deserialized != null) return deserialized.Where(x => x > 0).ToHashSet();
            }

            var ids = (await _fixtureRepository.GetTeamIdsByLeagueAsync(leagueId, season)).Where(x => x > 0).ToHashSet();
            await _redisCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(ids.ToList(), JsonSerializeOptions), TimeSpan.FromMinutes(10));
            return ids;
        }

        public async Task<TeamDetailDto?> GetByIdAsync(int id)
        {
            var team = await _teamRepository.GetByIdAsync(id);
            var venue = new Venue();

            if (team == null)
            {
                var teamData = await _apiFootballClient.GetTeamByIdAsync(id);
                if (teamData != null && teamData.Value.Team != null)
                {
                    team = teamData.Value.Team;
                    venue = teamData.Value.Venue;
                    await _teamRepository.UpsertAsync(team);
                    if (venue != null && venue.Id > 0)
                    {
                        await _venueRepository.UpsertAsync(venue);
                    }
                }
            }
            else
            {
                if (team.VenueId.HasValue && team.VenueId.Value > 0)
                {
                    venue = await _venueRepository.GetByIdAsync(team.VenueId.Value) ?? new Venue();
                }
            }

            if (team == null) return null;

            return new TeamDetailDto { Team = NormalizeTeam(team), Venue = NormalizeVenue(venue ?? new Venue()) };
        }
    }
}
