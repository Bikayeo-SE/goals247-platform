using System;
using System.Threading;
using System.Threading.Tasks;

namespace MainApp.Application.Interfaces
{
    public interface IApiFootballRateLimitState
    {
        Task<DateTimeOffset?> GetBlockedUntilUtcAsync();
        Task SetBlockedUntilUtcAsync(DateTimeOffset untilUtc, TimeSpan? expiry = null);
        Task DelayIfBlockedAsync(CancellationToken cancellationToken);
    }
}

