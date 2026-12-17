using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class LeagueService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly ILeagueRepository _leagueRepository;
        private readonly IStandingRepository _standingRepository;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IRedisCacheService _redisCache;

        public LeagueService(ILeagueRepository leagueRepository, IStandingRepository standingRepository, IFixtureRepository fixtureRepository, IRedisCacheService redisCache)
        {
            _leagueRepository = leagueRepository;
            _standingRepository = standingRepository;
            _fixtureRepository = fixtureRepository;
            _redisCache = redisCache;
        }

        public async Task<IEnumerable<League>> GetAllAsync()
        {
            var cacheKey = "leagues:all";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<League>>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var leagues = (await _leagueRepository.GetAllAsync()).ToList();
            var result = leagues;
            var serialized = JsonSerializer.Serialize(result, JsonSerializeOptions);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(5));

            return result;
        }

        public async Task<IEnumerable<League>> GetAvailableLeaguesAsync()
        {
            var cacheKey = "leagues:available";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
            {
                var deserialized = JsonSerializer.Deserialize<List<League>>(cached, JsonOptions);
                if (deserialized != null) return deserialized;
            }

            var availableLeagueIds = (await _fixtureRepository.GetDistinctLeagueIdsAsync())
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            var leagues = availableLeagueIds.Count > 0
                ? (await _leagueRepository.GetByIdsAsync(availableLeagueIds)).ToList()
                : new List<League>();

            // Batch fetch all seasons for all leagues at once (instead of N+1 loop)
            var seasonsByLeague = await _fixtureRepository.GetDistinctSeasonsByLeagueIdsAsync(
                leagues.Select(l => l.Id));
            
            foreach (var league in leagues)
            {
                var availableSeasonYears = seasonsByLeague.TryGetValue(league.Id, out var seasons) 
                    ? seasons.ToList() 
                    : new List<int>();
                var availableSeasonYearsSet = new HashSet<int>(availableSeasonYears);
                
                // Filter the seasons from DB to only those available in Fixtures
                var filteredSeasons = league.Seasons
                    .Where(s => availableSeasonYearsSet.Contains(s.Year))
                    .ToList();
                
                // Fallback: If DB didn't have Seasons populated yet, create dummy ones
                if (!filteredSeasons.Any() && availableSeasonYears.Any())
                {
                    filteredSeasons = availableSeasonYears.Select(s => new Season 
                    { 
                        Year = s, 
                        Current = s == availableSeasonYears.Max() 
                    }).ToList();
                }

                league.Seasons = filteredSeasons;
            }

            var serialized = JsonSerializer.Serialize(leagues, JsonSerializeOptions);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(5));

            return leagues;
        }

        public async Task<League> GetByIdAsync(int id)
        {
            return await _leagueRepository.GetByIdAsync(id);
        }
    }
}
