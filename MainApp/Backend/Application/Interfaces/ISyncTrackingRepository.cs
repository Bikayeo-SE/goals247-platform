using System.Collections.Generic;
using MainApp.Domain.Entities;
using System.Threading.Tasks;

namespace MainApp.Application.Interfaces
{
    public interface ISyncTrackingRepository
    {
        Task<SyncTracking?> GetAsync(string dataType, int leagueId, int season);
        Task<IEnumerable<SyncTracking>> GetByTypeAsync(string dataType);
        Task<IEnumerable<SyncTracking>> GetPendingByTypeAsync(string dataType);
        Task UpsertAsync(SyncTracking tracking);
        Task MarkStartedAsync(string dataType, int leagueId, int season);
        Task MarkDoneAsync(string dataType, int leagueId, int season);
        Task MarkFailedAsync(string dataType, int leagueId, int season, string error);
    }
}
