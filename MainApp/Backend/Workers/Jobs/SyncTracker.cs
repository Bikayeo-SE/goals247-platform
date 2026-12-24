using System;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace MainApp.Workers.Jobs
{
    /// <summary>
    /// Helper that manages SyncTracking with the statuses started/done/failed.
    /// 
    /// How it works:
    /// 1. Before crawling: MarkStartedAsync → status="started", RetryCount++
    /// 2. Crawl xong:         MarkDoneAsync → status="done"
    /// 3. Exception/Limit:    MarkFailedAsync → status="failed", ghi error
    /// 4. The next day:       GetPendingByTypeAsync → takes status "started" or "failed" to resume
    /// </summary>
    public class SyncTracker
    {
        private readonly ISyncTrackingRepository _repo;
        private readonly ILogger _logger;

        public SyncTracker(ISyncTrackingRepository repo, ILogger logger)
        {
            _repo = repo;
            _logger = logger;
        }

        /// <summary>Marks a crawl as started. Skips it when already "done" (skip = true).</summary>
        public async Task<bool> TryMarkStartedAsync(string dataType, int leagueId, int season)
        {
            var existing = await _repo.GetAsync(dataType, leagueId, season);
            if (existing != null && existing.Status == "done")
            {
                _logger.LogInformation("SyncTracking {DataType}/{LeagueId}/{Season} already done. Skipping.", dataType, leagueId, season);
                return false; // skip
            }

            await _repo.MarkStartedAsync(dataType, leagueId, season);
            _logger.LogInformation("SyncTracking {DataType}/{LeagueId}/{Season} → started (retry #{Retry})",
                dataType, leagueId, season, (existing?.RetryCount ?? 0) + 1);
            return true; // proceed
        }

        /// <summary>Marks a crawl as successful.</summary>
        public Task MarkDoneAsync(string dataType, int leagueId, int season)
        {
            _logger.LogInformation("SyncTracking {DataType}/{LeagueId}/{Season} → done.", dataType, leagueId, season);
            return _repo.MarkDoneAsync(dataType, leagueId, season);
        }

        /// <summary>Marks a crawl as failed (rate limit, exception...).</summary>
        public Task MarkFailedAsync(string dataType, int leagueId, int season, string error)
        {
            _logger.LogWarning("SyncTracking {DataType}/{LeagueId}/{Season} → failed: {Error}", dataType, leagueId, season, error);
            return _repo.MarkFailedAsync(dataType, leagueId, season, error);
        }
    }
}
