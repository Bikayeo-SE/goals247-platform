using MongoDB.Driver;
using Domain.Entities;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections;

namespace Infrastructure.Data
{
    public class MongoDbContext
    {
        private readonly IMongoDatabase _database;

        public MongoDbContext(IConfiguration configuration)
        {
            var connectionString = ResolveConnectionString(configuration);
            var databaseName = configuration["DatabaseName"] ?? "streamerPortal";
            
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "MongoDB connection string is not set. " +
                    "Set one of the following environment variables: " +
                    "'ConnectionStrings__MongoDb', 'MONGODB_URL', 'MONGODB_URI', or 'MONGO_URL'.");
            }

            var client = new MongoClient(connectionString);
            _database = client.GetDatabase(databaseName);
        }

        /// <summary>
        /// Resolves MongoDB connection string from multiple sources (4-tier fallback).
        /// </summary>
        private static string? ResolveConnectionString(IConfiguration configuration)
        {
            // Priority 1: Standard .NET configuration
            var connStr = configuration.GetConnectionString("MongoDb");
            if (!string.IsNullOrWhiteSpace(connStr))
                return connStr;

            // Priority 2: Direct environment variables (common on Railway, Render, Heroku, etc.)
            var envVarNames = new[] { "MONGODB_URL", "MONGODB_URI", "MONGO_URL" };
            foreach (var envName in envVarNames)
            {
                var envValue = Environment.GetEnvironmentVariable(envName);
                if (!string.IsNullOrWhiteSpace(envValue))
                    return envValue;
            }

            // Priority 3: Scan ALL environment variables for anything containing "mongo"
            foreach (DictionaryEntry env in Environment.GetEnvironmentVariables())
            {
                var key = env.Key?.ToString() ?? string.Empty;
                if (key.IndexOf("mongo", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var value = env.Value?.ToString();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }

            // Priority 4: Construct from individual components
            var host = Environment.GetEnvironmentVariable("MONGO_HOST")
                    ?? Environment.GetEnvironmentVariable("MONGODB_HOST");
            if (!string.IsNullOrWhiteSpace(host) && host != "localhost")
            {
                var port = Environment.GetEnvironmentVariable("MONGO_PORT")
                        ?? Environment.GetEnvironmentVariable("MONGODB_PORT") ?? "27017";
                var user = Environment.GetEnvironmentVariable("MONGO_USER")
                        ?? Environment.GetEnvironmentVariable("MONGODB_USER")
                        ?? Environment.GetEnvironmentVariable("MONGO_INITDB_ROOT_USERNAME");
                var password = Environment.GetEnvironmentVariable("MONGO_PASSWORD")
                            ?? Environment.GetEnvironmentVariable("MONGODB_PASSWORD")
                            ?? Environment.GetEnvironmentVariable("MONGO_INITDB_ROOT_PASSWORD");
                var db = Environment.GetEnvironmentVariable("MONGO_DATABASE")
                      ?? Environment.GetEnvironmentVariable("MONGODB_DATABASE") ?? "streamerPortal";
                var authSource = Environment.GetEnvironmentVariable("MONGO_AUTH_SOURCE")
                              ?? Environment.GetEnvironmentVariable("MONGODB_AUTH_SOURCE") ?? "admin";
                var srv = Environment.GetEnvironmentVariable("MONGO_SRV") ?? "false";

                var authPart = (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(password))
                    ? $"{Uri.EscapeDataString(user!)}:{Uri.EscapeDataString(password!)}@" : "";
                var scheme = srv.Equals("true", StringComparison.OrdinalIgnoreCase) ? "mongodb+srv" : "mongodb";
                var portPart = srv.Equals("true", StringComparison.OrdinalIgnoreCase) ? "" : $":{port}";
                return $"{scheme}://{authPart}{host}{portPart}/{db}?authSource={authSource}";
            }

            return null;
        }

        public IMongoCollection<User> Users => _database.GetCollection<User>("Users");
        public IMongoCollection<StreamSession> StreamSessions => _database.GetCollection<StreamSession>("StreamSessions");
        public IMongoCollection<StreamerHourlyRate> StreamerHourlyRates => _database.GetCollection<StreamerHourlyRate>("StreamerHourlyRates");
        public IMongoCollection<TrackingEvent> TrackingEvents => _database.GetCollection<TrackingEvent>("TrackingEvents");
    }
}
