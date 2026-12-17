using System.Collections.Generic;
using System.Threading.Tasks;
using MainApp.Domain.Entities;

namespace MainApp.Application.Interfaces
{
    public interface ILeagueRepository
    {
        Task<IEnumerable<League>> GetAllAsync();
        Task<League> GetByIdAsync(int id);
        Task<IEnumerable<League>> GetByIdsAsync(IEnumerable<int> ids);
        Task UpsertAsync(League league);
    }
}
