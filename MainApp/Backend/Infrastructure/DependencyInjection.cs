using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using MainApp.Infrastructure.Data;
using MainApp.Infrastructure.Data.Repositories;
using MainApp.Infrastructure.ExternalServices;
using MainApp.Infrastructure.Data.Cache;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using StackExchange.Redis;

namespace MainApp.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            MongoDbConfig.RegisterClassMaps();

            // Diagnostic: log startup info
            var env = configuration["ASPNETCORE_ENVIRONMENT"]
                ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? "unknown";
            Console.WriteLine($"[Infra] Starting AddInfrastructure. ENVIRONMENT={env}");
            Console.WriteLine($"[Infra] Env var count: {Environment.GetEnvironmentVariables().Count}");

            var apiHttpOptions = new ApiFootballHttpClientOptions();
            configuration.GetSection("ApiFootball:Http").Bind(apiHttpOptions);

            // MongoDB - resolve connection string from multiple sources
            var mongoConn = ResolveConnectionString(configuration, "MongoDb",
                new[] { "MONGODB_URL", "MONGODB_URI", "MONGO_URL" });

            if (string.IsNullOrWhiteSpace(mongoConn))
            {
                if (env?.Equals("Development", StringComparison.OrdinalIgnoreCase) == true)
                {
                    mongoConn = "mongodb://localhost:27017";
                }
                else
                {
                    throw new InvalidOperationException(
                        "MongoDB connection string is not set. " +
                        "Set one of the following environment variables: " +
                        "'ConnectionStrings__MongoDb', 'MONGODB_URL', 'MONGODB_URI', or 'MONGO_URL'. " +
                        "Or set ASPNETCORE_ENVIRONMENT to 'Development' to use the default localhost:27017.");
                }
            }
            var mongoDbName = configuration["MongoDbSettings:DatabaseName"] ?? "MainApp";
            var client = new MongoClient(mongoConn);
            var database = client.GetDatabase(mongoDbName);
            services.AddSingleton<IMongoClient>(client);
            services.AddSingleton<IMongoDatabase>(database);

            // Create MongoDB indexes at startup (idempotent)
            MongoDbConfig.EnsureIndexesAsync(database).GetAwaiter().GetResult();

            // Redis - resolve connection string from multiple sources
            var redisConn = ResolveConnectionString(configuration, "Redis",
                new[] { "REDIS_URL", "REDIS_CONNECTION_STRING" });

            if (string.IsNullOrWhiteSpace(redisConn))
            {
                redisConn = "localhost:6379";
            }

            // Railway REDIS_URL is in format: redis://default:password@host:port
            // StackExchange.Redis expects: host:port,password=xxx,abortConnect=false
            var redisConfig = NormalizeRedisConnectionString(redisConn);
            Console.WriteLine($"[Infra] Redis connecting to: {redisConfig}");

            services.AddSingleton<IConnectionMultiplexer>(sp =>
            {
                var options = ConfigurationOptions.Parse(redisConfig);
                options.AbortOnConnectFail = false; // Don't crash if Redis is temporarily unreachable
                options.ConnectTimeout = 10000;
                options.ConnectRetry = 5;
                return ConnectionMultiplexer.Connect(options);
            });
            services.AddSingleton<IRedisCacheService, RedisCacheService>();
            services.AddSingleton<IApiFootballRateLimitState, ApiFootballRateLimitState>();

            // Repositories
            services.AddScoped<ICountryRepository, CountryRepository>();
            services.AddScoped<ILeagueRepository, LeagueRepository>();
            services.AddScoped<ITeamRepository, TeamRepository>();
            services.AddScoped<IVenueRepository, VenueRepository>();
            services.AddScoped<IPlayerRepository, PlayerRepository>();
            services.AddScoped<IFixtureRepository, FixtureRepository>();
            services.AddScoped<IMatchDetailsRepository, MatchDetailsRepository>();
            services.AddScoped<IStandingRepository, StandingRepository>();
            services.AddScoped<IMatchPredictionRepository, MatchPredictionRepository>();
            services.AddScoped<IMatchOddsRepository, MatchOddsRepository>();
            services.AddScoped<IMatchH2HRepository, MatchH2HRepository>();
            services.AddScoped<ITopScorerRepository, TopScorerRepository>();
            services.AddScoped<ICoachRepository, CoachRepository>();
            services.AddScoped<IWorldCupDigestItemRepository, WorldCupDigestItemRepository>();
            services.AddScoped<INewsArticleRepository, NewsArticleRepository>();
            services.AddScoped<ISyncTrackingRepository, SyncTrackingRepository>();
            services.AddScoped<ILiveRoomRepository, LiveRoomRepository>();
            services.AddScoped<IStreamerPortalSessionRepository, StreamerPortalSessionRepository>();
            services.AddScoped<IStreamerPortalUserRepository, StreamerPortalUserRepository>();
            services.AddScoped<IViewerUserRepository, ViewerUserRepository>();
            services.AddScoped<ILiveRoomCommentRepository, LiveRoomCommentRepository>();
            services.AddScoped<IAppSettingRepository, AppSettingRepository>();
            services.AddScoped<IWorkerErrorLogRepository, WorkerErrorLogRepository>();
            services.AddScoped<ILeagueSeasonRepository, LeagueSeasonRepository>();

            // External Services
            services.Configure<ApiFootballHttpClientOptions>(configuration.GetSection("ApiFootball:Http"));
            services.AddHttpClient<IApiFootballClient, ApiFootballClient>((sp, client) =>
            {
                var apiKey = configuration["ApiFootball:ApiKey"];
                if (string.IsNullOrEmpty(apiKey)) throw new ArgumentNullException("ApiKey missing");

                var options = sp.GetRequiredService<IOptions<ApiFootballHttpClientOptions>>().Value;
                client.BaseAddress = new Uri("https://v3.football.api-sports.io/");
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", apiKey);
            })
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var options = sp.GetRequiredService<IOptions<ApiFootballHttpClientOptions>>().Value;
                return new SocketsHttpHandler
                {
                    ConnectTimeout = TimeSpan.FromSeconds(options.ConnectTimeoutSeconds),
                    PooledConnectionLifetime = TimeSpan.FromMinutes(options.PooledConnectionLifetimeMinutes),
                    PooledConnectionIdleTimeout = TimeSpan.FromMinutes(options.PooledConnectionIdleTimeoutMinutes),
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
                };
            })
            .SetHandlerLifetime(TimeSpan.FromMinutes(apiHttpOptions.HandlerLifetimeMinutes));

            // App Services
            services.AddScoped<CountryService>();
            services.AddScoped<LeagueService>();
            services.AddScoped<TeamService>();
            services.AddScoped<VenueService>();
            services.AddScoped<PlayerService>();
            services.AddScoped<StandingService>();
            services.AddScoped<FixtureService>();
            services.AddScoped<OracleInferenceService>();
            services.AddScoped<TopScorerService>();
            services.AddScoped<CoachService>();
            services.AddScoped<WorldCupService>();
            services.AddScoped<NewsService>();
            services.AddScoped<LivestreamService>();
            services.AddScoped<ViewerAuthService>();
            services.AddScoped<LiveRoomCommentService>();
            services.AddScoped<AppSettingService>();

            return services;
        }

        /// <summary>
        /// Resolves a connection string by checking multiple sources in order:
        /// 1. Standard .NET configuration (appsettings.json / ConnectionStrings__Xyz env var)
        /// 2. Named environment variables (e.g., MONGODB_URL, REDIS_URL)
        /// 3. Scans ALL environment variables for keys containing the service name (case-insensitive)
        /// </summary>
        private static string? ResolveConnectionString(IConfiguration configuration, string configKey, string[] envVarNames)
        {
            // Priority 1: Standard .NET configuration (appsettings.json or ConnectionStrings__Xyz env var)
            var connStr = configuration.GetConnectionString(configKey);
            if (!string.IsNullOrWhiteSpace(connStr))
            {
                Console.WriteLine($"[Infra] Found {configKey} connection string from .NET configuration.");
                return connStr;
            }

            // Priority 2: Specific named environment variables (common on Railway, Render, Heroku, etc.)
            foreach (var envName in envVarNames)
            {
                var envValue = Environment.GetEnvironmentVariable(envName);
                if (!string.IsNullOrWhiteSpace(envValue))
                {
                    Console.WriteLine($"[Infra] Found {configKey} connection string from env var '{envName}'.");
                    return envValue;
                }
            }

            // Priority 3: Scan ALL environment variables for anything containing the service name
            // This catches any naming variation across platforms (e.g., RAILWAY_MONGODB_URL, etc.)
            var serviceHint = configKey.ToLowerInvariant();
            foreach (DictionaryEntry env in Environment.GetEnvironmentVariables())
            {
                var key = env.Key?.ToString() ?? string.Empty;
                if (key.IndexOf(serviceHint, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var value = env.Value?.ToString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        Console.WriteLine($"[Infra] Found {configKey} connection string from scanned env var '{key}'.");
                        return value;
                    }
                }
            }

            // Priority 4: Try to construct from individual env var components
            // Some platforms set MONGO_HOST, MONGO_PORT, MONGO_USER, MONGO_PASSWORD separately
            if (configKey.Equals("MongoDb", StringComparison.OrdinalIgnoreCase))
            {
                var constructed = TryConstructMongoUrl();
                if (constructed != null)
                {
                    Console.WriteLine($"[Infra] Constructed {configKey} connection string from individual env vars.");
                    return constructed;
                }
            }

            // Diagnostic: print all env var names to help debugging
            Console.WriteLine($"[Infra] WARNING: No {configKey} connection string found. Available env vars:");
            foreach (DictionaryEntry env in Environment.GetEnvironmentVariables())
            {
                var key = env.Key?.ToString() ?? string.Empty;
                var val = env.Value?.ToString() ?? string.Empty;
                // Only show relevant/safe vars (hide full secrets)
                var displayVal = val.Length > 30 ? val.Substring(0, 30) + "..." : val;
                if (key.IndexOf("MONGO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("REDIS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("CONNECTION", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("DATABASE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("URL", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Console.WriteLine($"[Infra]   {key} = {displayVal}");
                }
            }

            return null;
        }

        /// <summary>
        /// Tries to construct a MongoDB connection URL from individual environment variable components.
        /// Handles cases where platforms set MONGO_HOST, MONGO_PORT, etc. separately.
        /// </summary>
        private static string? TryConstructMongoUrl()
        {
            var host = Environment.GetEnvironmentVariable("MONGO_HOST")
                    ?? Environment.GetEnvironmentVariable("MONGODB_HOST")
                    ?? "localhost";
            var port = Environment.GetEnvironmentVariable("MONGO_PORT")
                    ?? Environment.GetEnvironmentVariable("MONGODB_PORT")
                    ?? "27017";
            var user = Environment.GetEnvironmentVariable("MONGO_USER")
                    ?? Environment.GetEnvironmentVariable("MONGODB_USER")
                    ?? Environment.GetEnvironmentVariable("MONGO_INITDB_ROOT_USERNAME");
            var password = Environment.GetEnvironmentVariable("MONGO_PASSWORD")
                        ?? Environment.GetEnvironmentVariable("MONGODB_PASSWORD")
                        ?? Environment.GetEnvironmentVariable("MONGO_INITDB_ROOT_PASSWORD");
            var db = Environment.GetEnvironmentVariable("MONGO_DATABASE")
                  ?? Environment.GetEnvironmentVariable("MONGODB_DATABASE")
                  ?? "mainapp";
            var authSource = Environment.GetEnvironmentVariable("MONGO_AUTH_SOURCE")
                          ?? Environment.GetEnvironmentVariable("MONGODB_AUTH_SOURCE")
                          ?? "admin";
            var srv = Environment.GetEnvironmentVariable("MONGO_SRV") ?? "false";

            // Only construct if we have a non-localhost host or a user/password (indicates it was explicitly set)
            bool hasCustomHost = !string.IsNullOrWhiteSpace(host) && host != "localhost";
            bool hasCredentials = !string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(password);

            if (hasCustomHost || hasCredentials)
            {
                var scheme = srv.Equals("true", StringComparison.OrdinalIgnoreCase) ? "mongodb+srv" : "mongodb";
                var authPart = hasCredentials ? $"{Uri.EscapeDataString(user!)}:{Uri.EscapeDataString(password!)}@" : "";
                var portPart = srv.Equals("true", StringComparison.OrdinalIgnoreCase) ? "" : $":{port}";
                return $"{scheme}://{authPart}{host}{portPart}/{db}?authSource={authSource}";
            }

            return null;
        }

        /// <summary>
        /// Normalizes Redis connection string from various formats (especially Railway's redis:// URL)
        /// into the format StackExchange.Redis expects: host:port,password=xxx
        /// </summary>
        private static string NormalizeRedisConnectionString(string raw)
        {
            // If it's a redis:// or rediss:// URL, parse it
            if (raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var uri = new Uri(raw);
                    var host = uri.Host;
                    var port = uri.Port > 0 ? uri.Port : 6379;
                    var ssl = raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase);

                    var password = string.Empty;
                    if (!string.IsNullOrEmpty(uri.UserInfo))
                    {
                        var parts = uri.UserInfo.Split(':');
                        password = parts.Length > 1 ? parts[1] : parts[0];
                    }

                    var config = $"{host}:{port}";
                    if (!string.IsNullOrEmpty(password))
                        config += $",password={password}";
                    if (ssl)
                        config += ",ssl=true";
                    config += ",abortConnect=false";

                    return config;
                }
                catch
                {
                    // If parsing fails, use raw with abortConnect=false appended
                    return $"{raw},abortConnect=false";
                }
            }

            // Already in StackExchange.Redis format, just add abortConnect=false if not present
            if (raw.IndexOf("abortConnect=", StringComparison.OrdinalIgnoreCase) < 0)
                raw += ",abortConnect=false";

            return raw;
        }
    }
}
