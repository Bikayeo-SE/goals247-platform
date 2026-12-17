using System;

namespace MainApp.Application.Exceptions
{
    public class ApiFootballRateLimitException : Exception
    {
        public ApiFootballRateLimitException(DateTimeOffset blockedUntilUtc, string? endpoint = null, int? statusCode = null)
            : base($"API-Football rate limited until {blockedUntilUtc:O}{(string.IsNullOrWhiteSpace(endpoint) ? string.Empty : $" for endpoint: {endpoint}")}.")
        {
            BlockedUntilUtc = blockedUntilUtc;
            Endpoint = endpoint;
            StatusCode = statusCode;
        }

        public DateTimeOffset BlockedUntilUtc { get; }
        public string? Endpoint { get; }
        public int? StatusCode { get; }
    }
}

