using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public class TopScorerService
    {
        private readonly ITopScorerRepository _topScorerRepository;

        public TopScorerService(ITopScorerRepository topScorerRepository)
        {
            _topScorerRepository = topScorerRepository;
        }

        public async Task<TopScorer> GetByLeagueAndSeasonAsync(int leagueId, int season)
        {
            return await _topScorerRepository.GetByLeagueAndSeasonAsync(leagueId, season);
        }
    }
}
