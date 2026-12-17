using System;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;

namespace MainApp.Infrastructure.ExternalServices
{
    public class ApiFootballRateLimitState : IApiFootballRateLimitState
    {
        private const string BlockedUntilKey = "api-football:blocked-until-utc";
        private const long UnixSecondsMillisecondsThreshold = 10_000_000_000;
        private static readonly TimeSpan MaxBlockDuration = TimeSpan.FromHours(24);
        private static readonly TimeSpan DefaultJitterMax = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan DefaultExpiryBuffer = TimeSpan.FromMinutes(5);

        private readonly IRedisCacheService _redisCache;

        public ApiFootballRateLimitState(IRedisCacheService redisCache)
        {
            _redisCache = redisCache;
        }

        public async Task<DateTimeOffset?> GetBlockedUntilUtcAsync()
        {
            var value = await _redisCache.GetStringAsync(BlockedUntilKey);
            if (string.IsNullOrWhiteSpace(value)) return null;

            if (!long.TryParse(value, out var unixSeconds)) return null;
            if (unixSeconds > UnixSecondsMillisecondsThreshold)
            {
                unixSeconds /= 1000;
            }

            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            }
            catch
            {
                return null;
            }
        }

        public async Task SetBlockedUntilUtcAsync(DateTimeOffset untilUtc, TimeSpan? expiry = null)
        {
            var unixSeconds = untilUtc.ToUnixTimeSeconds();
            var ttl = expiry ?? CalculateExpiry(untilUtc);
            await _redisCache.SetStringAsync(BlockedUntilKey, unixSeconds.ToString(), ttl);
        }

        public async Task DelayIfBlockedAsync(CancellationToken cancellationToken)
        {
            var blockedUntilUtc = await GetBlockedUntilUtcAsync();
            if (blockedUntilUtc == null) return;

            var now = DateTimeOffset.UtcNow;
            if (blockedUntilUtc.Value - now > MaxBlockDuration)
            {
                try
                {
                    await _redisCache.RemoveAsync(BlockedUntilKey);
                }
                catch
                {
                }
                return;
            }

            if (blockedUntilUtc <= now)
            {
                try
                {
                    await _redisCache.RemoveAsync(BlockedUntilKey);
                }
                catch
                {
                }
                return;
            }

            var delay = blockedUntilUtc.Value - now;
            var jitterMs = Random.Shared.Next(0, (int)DefaultJitterMax.TotalMilliseconds + 1);
            var jitter = TimeSpan.FromMilliseconds(jitterMs);
            await Task.Delay(delay + jitter, cancellationToken);
        }

        private static TimeSpan CalculateExpiry(DateTimeOffset untilUtc)
        {
            var now = DateTimeOffset.UtcNow;
            var ttl = untilUtc - now + DefaultExpiryBuffer;
            return ttl <= TimeSpan.Zero ? DefaultExpiryBuffer : ttl;
        }
    }
}
