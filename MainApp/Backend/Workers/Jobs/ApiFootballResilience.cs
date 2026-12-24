using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Exceptions;
using MainApp.Infrastructure.ExternalServices;
using Microsoft.Extensions.Logging;

namespace MainApp.Workers.Jobs
{
    internal static class ApiFootballResilience
    {
        public static readonly TimeSpan DefaultMaxRetryDuration = TimeSpan.FromMinutes(10);

        public static async Task<(bool Success, T? Result)> TryExecuteAsync<T>(
            Func<CancellationToken, Task<T>> action,
            ILogger logger,
            ApiFootballHttpClientOptions options,
            string operation,
            CancellationToken cancellationToken,
            TimeSpan? maxRetryDuration = null)
        {
            var budget = maxRetryDuration ?? DefaultMaxRetryDuration;
            var startUtc = DateTime.UtcNow;
            var attempt = 0;
            Exception? lastException = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var result = await action(cancellationToken);
                    return (true, result);
                }
                catch (ApiFootballRateLimitException)
                {
                    throw;
                }
                catch (Exception ex) when (IsTransient(ex, cancellationToken))
                {
                    lastException = ex;
                    if (DateTime.UtcNow - startUtc >= budget)
                    {
                        logger.LogError(ex, "Transient error during {Operation}. Retry budget exceeded ({BudgetMinutes} minutes). Skipping.", operation, (int)budget.TotalMinutes);
                        return (false, default);
                    }

                    var delay = ComputeDelay(attempt, options);
                    attempt++;
                    logger.LogWarning(ex, "Transient error during {Operation}. Retrying in {DelayMs}ms.", operation, (int)delay.TotalMilliseconds);
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }

        public static async Task<bool> TryExecuteAsync(
            Func<CancellationToken, Task> action,
            ILogger logger,
            ApiFootballHttpClientOptions options,
            string operation,
            CancellationToken cancellationToken,
            TimeSpan? maxRetryDuration = null)
        {
            var result = await TryExecuteAsync<object?>(
                async ct =>
                {
                    await action(ct);
                    return null;
                },
                logger,
                options,
                operation,
                cancellationToken,
                maxRetryDuration);
            return result.Success;
        }

        private static bool IsTransient(Exception ex, CancellationToken cancellationToken)
        {
            if (ex is OperationCanceledException)
            {
                return !cancellationToken.IsCancellationRequested;
            }

            return ex is HttpRequestException || ex is IOException || ex is TimeoutException;
        }

        private static TimeSpan ComputeDelay(int attempt, ApiFootballHttpClientOptions options)
        {
            var cappedAttempt = Math.Min(attempt, 10);
            var exp = Math.Pow(2, cappedAttempt);
            var backoffMs = (int)Math.Min(options.MaxDelayMs, options.BaseDelayMs * exp);
            var jitterMs = Random.Shared.Next(0, options.JitterMs + 1);
            return TimeSpan.FromMilliseconds(backoffMs + jitterMs);
        }
    }
}
