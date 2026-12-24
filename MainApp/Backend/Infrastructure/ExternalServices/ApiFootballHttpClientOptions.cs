using System;

namespace MainApp.Infrastructure.ExternalServices
{
    public sealed class ApiFootballHttpClientOptions
    {
        public int TimeoutSeconds { get; set; } = 60;
        public int ConnectTimeoutSeconds { get; set; } = 10;
        public int HandlerLifetimeMinutes { get; set; } = 10;
        public int PooledConnectionLifetimeMinutes { get; set; } = 10;
        public int PooledConnectionIdleTimeoutMinutes { get; set; } = 2;
        public int MaxRetries { get; set; } = 3;
        public int BaseDelayMs { get; set; } = 500;
        public int MaxDelayMs { get; set; } = 8000;
        public int JitterMs { get; set; } = 250;
    }
}
