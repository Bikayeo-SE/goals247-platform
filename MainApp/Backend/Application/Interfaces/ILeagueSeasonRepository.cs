using System.Collections.Generic;
using System.Threading.Tasks;
using MainApp.Domain.Entities;

namespace MainApp.Application.Interfaces
{
    public interface ILeagueSeasonRepository
    {
        /// <summary>Gets the next entry with status "not_yet", ordered by tier ASC, leagueId ASC, season ASC</summary>
        Task<LeagueSeason?> GetNextNotYetAsync();

        /// <summary>Gets all entries (used for initialisation)</summary>
        Task<IEnumerable<LeagueSeason>> GetAllAsync();

        /// <summary>Upserts one entry</summary>
        Task UpsertAsync(LeagueSeason entry);

        /// <summary>Counts entries by status</summary>
        Task<long> CountByStatusAsync(string status);

        /// <summary>Deletes the entries with status "not_yet" (used to re-crawl from scratch)</summary>
        Task<long> DeleteNotYetAsync();

        /// <summary>
        /// Gets the set of leagueIds that are ready (at least one season fully crawled).
        /// The Realtime/Oracle workers only process fixtures from these leagues, to avoid showing "Unknown Team".
        /// </summary>
        Task<HashSet<int>> GetReadyLeagueIdsAsync();
    }
}
