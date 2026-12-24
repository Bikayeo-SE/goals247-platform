using System;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace MainApp.Workers
{
    /// <summary>
    /// Writes crawl errors to the MongoDB collection worker_error_logs.
    /// Stateless singleton, safe to use from a Scoped scope in a worker.
    /// </summary>
    public static class WorkerErrorLogger
    {
        /// <summary>
        /// Writes one exception to the MongoDB error log.
        /// Never throws, so the worker is not interrupted.
        /// </summary>
        public static async Task LogAsync(
            IWorkerErrorLogRepository repo,
            ILogger logger,
            string workerName,
            string context,
            Exception ex,
            int leagueId = 0,
            int season = 0)
        {
            try
            {
                var log = new WorkerErrorLog
                {
                    WorkerName = workerName,
                    Context = context,
                    LeagueId = leagueId,
                    Season = season,
                    ErrorType = ClassifyError(ex),
                    Message = ex.Message,
                    StackTrace = ex.StackTrace,
                    InnerMessage = ex.InnerException?.Message,
                    OccurredAt = DateTime.UtcNow
                };

                await repo.InsertAsync(log);
            }
            catch (Exception logEx)
            {
                // The DB error log could not be written - at least write to the console
                logger.LogError(logEx, "[WorkerErrorLogger] Failed to write error log for {Worker}/{Context}", workerName, context);
            }
        }

        private static string ClassifyError(Exception ex)
        {
            var typeName = ex.GetType().Name;
            if (typeName.Contains("RateLimit", StringComparison.OrdinalIgnoreCase))
                return "RateLimit";
            if (typeName.Contains("Json", StringComparison.OrdinalIgnoreCase)
                || typeName.Contains("Serialization", StringComparison.OrdinalIgnoreCase))
                return "JsonError";
            if (typeName.Contains("Http", StringComparison.OrdinalIgnoreCase)
                || typeName.Contains("Network", StringComparison.OrdinalIgnoreCase)
                || typeName.Contains("Timeout", StringComparison.OrdinalIgnoreCase))
                return "NetworkError";
            if (typeName.Contains("OperationCanceled", StringComparison.OrdinalIgnoreCase))
                return "Cancellation";
            return "Unknown";
        }
    }
}
