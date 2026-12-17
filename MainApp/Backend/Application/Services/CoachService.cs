using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class CoachService
    {
        private readonly ICoachRepository _coachRepository;
        private readonly IApiFootballClient _apiFootballClient;
        private readonly IRedisCacheService _redisCache;

        public CoachService(ICoachRepository coachRepository, IApiFootballClient apiFootballClient, IRedisCacheService redisCache)
        {
            _coachRepository = coachRepository;
            _apiFootballClient = apiFootballClient;
            _redisCache = redisCache;
        }

        public async Task<IEnumerable<Coach>> GetByTeamIdAsync(int teamId)
        {
            if (teamId <= 0) return Array.Empty<Coach>();

            var coaches = (await _coachRepository.GetByTeamIdAsync(teamId)).ToList();
            if (coaches.Count > 0) return coaches;

            var missKey = $"coaches:miss:team:{teamId}";
            var miss = await _redisCache.GetStringAsync(missKey);
            if (!string.IsNullOrWhiteSpace(miss)) return Array.Empty<Coach>();

            try
            {
                var fetched = (await _apiFootballClient.GetCoachesByTeamAsync(teamId)).ToList();
                if (fetched.Count > 0)
                {
                    foreach (var coach in fetched)
                    {
                        await _coachRepository.UpsertAsync(coach);
                    }

                    coaches = (await _coachRepository.GetByTeamIdAsync(teamId)).ToList();
                }
            }
            catch
            {
            }

            if (coaches.Count == 0)
            {
                await _redisCache.SetStringAsync(missKey, "1", TimeSpan.FromHours(6));
            }

            return coaches;
        }
    }
}
