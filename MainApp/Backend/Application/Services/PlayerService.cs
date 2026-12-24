using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class PlayerDetailDto
    {
        public Player Player { get; set; } = new();
        public Team Team { get; set; } = new();
    }

    public class PlayerService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions JsonSerializeOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly IPlayerRepository _playerRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly IFixtureRepository _fixtureRepository;
        private readonly IApiFootballClient _apiFootballClient;
        private readonly IRedisCacheService _redisCache;

        public PlayerService(IPlayerRepository playerRepository, ITeamRepository teamRepository, IFixtureRepository fixtureRepository, IApiFootballClient apiFootballClient, IRedisCacheService redisCache)
        {
            _playerRepository = playerRepository;
            _teamRepository = teamRepository;
            _fixtureRepository = fixtureRepository;
            _apiFootballClient = apiFootballClient;
            _redisCache = redisCache;
        }

        public async Task<PlayerDetailDto?> GetByIdAsync(int id)
        {
            var player = await _playerRepository.GetByIdAsync(id);
            var team = new Team();

            if (player == null)
            {
                var season = System.DateTime.UtcNow.Year;
                player = await _apiFootballClient.GetPlayerByIdAsync(id, season);
                if (player != null)
                {
                    await _playerRepository.UpsertAsync(player);
                }
            }

            if (player == null) return null;

            if (player.TeamId.HasValue && player.TeamId.Value > 0)
            {
                team = await _teamRepository.GetByIdAsync(player.TeamId.Value) ?? new Team();
            }

            return new PlayerDetailDto { Player = player, Team = team };
        }

        public async Task<IEnumerable<Player>> GetByTeamIdAsync(int teamId)
        {
            var players = await _playerRepository.GetByTeamIdAsync(teamId);
            return players;
        }

        public async Task<IEnumerable<Player>> SearchAsync(string query, int? teamId = null, int? season = null, int limit = 50, int skip = 0)
        {
            limit = Math.Clamp(limit, 1, 100);
            skip = Math.Max(0, skip);
            query = query?.Trim() ?? string.Empty;

            IEnumerable<Player> players;
            
            if (teamId.HasValue)
            {
                var resolvedSeason = season ?? await ResolveSeasonFromFixturesAsync(teamId.Value) ?? DateTime.UtcNow.Year;
                var missKey = $"players:miss:team:{teamId.Value}:season:{resolvedSeason}";
                var miss = await _redisCache.GetStringAsync(missKey);

                players = await _playerRepository.GetByTeamIdAsync(teamId.Value);

                if (!players.Any() && string.IsNullOrWhiteSpace(miss))
                {
                    try
                    {
                        var fetched = await _apiFootballClient.GetPlayersByTeamAsync(teamId.Value, resolvedSeason);
                        foreach (var p in fetched)
                        {
                            await _playerRepository.UpsertAsync(p);
                        }

                        players = await _playerRepository.GetByTeamIdAsync(teamId.Value);
                    }
                    catch
                    {
                    }

                    if (!players.Any())
                    {
                        await _redisCache.SetStringAsync(missKey, "1", TimeSpan.FromHours(6));
                    }
                }
            }
            else if (string.IsNullOrWhiteSpace(query))
            {
                var take = Math.Min(limit + skip, 200);
                players = await _playerRepository.GetTopAsync(take);
            }
            else
            {
                players = await _playerRepository.SearchAsync(query);
            }

            return players.Skip(skip).Take(limit).ToList();
        }

        private async Task<int?> ResolveSeasonFromFixturesAsync(int teamId)
        {
            var recent = (await _fixtureRepository.GetRecentByTeamIdAsync(teamId, 1)).FirstOrDefault();
            if (recent != null && recent.Season > 0) return recent.Season;
            return null;
        }
    }
}
