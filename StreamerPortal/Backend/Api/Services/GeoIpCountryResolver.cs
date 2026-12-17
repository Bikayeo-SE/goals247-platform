using MaxMind.GeoIP2;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.Net;

namespace Api.Services
{
    public sealed class GeoIpCountryResolver : IDisposable
    {
        private readonly ILogger<GeoIpCountryResolver> _logger;
        private readonly string? _databasePath;
        private readonly DatabaseReader? _databaseReader;

        public GeoIpCountryResolver(IConfiguration configuration, IHostEnvironment environment, ILogger<GeoIpCountryResolver> logger)
        {
            _logger = logger;

            var configuredPath =
                configuration["GeoIp:DatabasePath"] ??
                Environment.GetEnvironmentVariable("GEOIP_DATABASE_PATH");

            if (string.IsNullOrWhiteSpace(configuredPath))
            {
                configuredPath = Path.Combine("Data", "GeoLite2-Country.mmdb");
            }

            _databasePath = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(environment.ContentRootPath, configuredPath);

            if (!File.Exists(_databasePath))
            {
                _logger.LogInformation("GeoIP database not found at {DatabasePath}. Falling back to proxy headers.", _databasePath);
                return;
            }

            try
            {
                _databaseReader = new DatabaseReader(_databasePath);
                _logger.LogInformation("GeoIP database loaded from {DatabasePath}.", _databasePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to load GeoIP database from {DatabasePath}. Falling back to proxy headers.", _databasePath);
            }
        }

        public GeoIpCountryResult Resolve(HttpContext httpContext)
        {
            var fromDatabase = ResolveFromDatabase(httpContext);
            if (fromDatabase != null)
            {
                return fromDatabase;
            }

            return ResolveFromHeaders(httpContext.Request.Headers);
        }

        public void Dispose()
        {
            _databaseReader?.Dispose();
        }

        private GeoIpCountryResult? ResolveFromDatabase(HttpContext httpContext)
        {
            if (_databaseReader == null)
            {
                return null;
            }

            var ip = GetClientIp(httpContext);
            if (ip == null || IsLocalOrPrivate(ip))
            {
                return null;
            }

            try
            {
                var response = _databaseReader.Country(ip);
                var isoCode = NormalizeCountryCode(response?.Country?.IsoCode);
                if (string.IsNullOrWhiteSpace(isoCode))
                {
                    return null;
                }

                var countryName = string.IsNullOrWhiteSpace(response?.Country?.Name)
                    ? isoCode
                    : response!.Country.Name;

                return new GeoIpCountryResult(isoCode, countryName, "maxmind-db", ip.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "GeoIP database lookup failed for IP {IpAddress}.", ip);
                return null;
            }
        }

        private static GeoIpCountryResult ResolveFromHeaders(IHeaderDictionary headers)
        {
            var candidates = new (string HeaderName, string Source)[]
            {
                ("CF-IPCountry", "cloudflare"),
                ("X-Vercel-IP-Country", "vercel"),
                ("CloudFront-Viewer-Country", "cloudfront"),
                ("X-AppEngine-Country", "appengine")
            };

            foreach (var candidate in candidates)
            {
                var countryCode = NormalizeCountryCode(headers[candidate.HeaderName].ToString());
                if (string.IsNullOrWhiteSpace(countryCode))
                {
                    continue;
                }

                return new GeoIpCountryResult(countryCode, ResolveCountryName(countryCode), candidate.Source, null);
            }

            return GeoIpCountryResult.Empty;
        }

        private static IPAddress? GetClientIp(HttpContext httpContext)
        {
            var request = httpContext.Request;

            var directCandidates = new[]
            {
                request.Headers["CF-Connecting-IP"].ToString(),
                request.Headers["True-Client-IP"].ToString(),
                request.Headers["X-Real-IP"].ToString()
            };

            foreach (var raw in directCandidates)
            {
                if (TryParseIp(raw, out var parsed))
                {
                    return parsed;
                }
            }

            var forwardedFor = request.Headers["X-Forwarded-For"].ToString();
            if (!string.IsNullOrWhiteSpace(forwardedFor))
            {
                var first = forwardedFor.Split(',')[0].Trim();
                if (TryParseIp(first, out var parsed))
                {
                    return parsed;
                }
            }

            return NormalizeIp(httpContext.Connection.RemoteIpAddress);
        }

        private static bool TryParseIp(string? raw, out IPAddress? ipAddress)
        {
            ipAddress = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            return IPAddress.TryParse(raw.Trim(), out ipAddress) && (ipAddress = NormalizeIp(ipAddress)) != null;
        }

        private static IPAddress? NormalizeIp(IPAddress? ipAddress)
        {
            if (ipAddress == null)
            {
                return null;
            }

            return ipAddress.IsIPv4MappedToIPv6 ? ipAddress.MapToIPv4() : ipAddress;
        }

        private static bool IsLocalOrPrivate(IPAddress ipAddress)
        {
            if (IPAddress.IsLoopback(ipAddress))
            {
                return true;
            }

            if (ipAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                var bytes = ipAddress.GetAddressBytes();
                return bytes[0] == 10 ||
                       (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                       (bytes[0] == 192 && bytes[1] == 168) ||
                       (bytes[0] == 169 && bytes[1] == 254) ||
                       bytes[0] == 127;
            }

            if (ipAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                return ipAddress.IsIPv6LinkLocal ||
                       ipAddress.IsIPv6SiteLocal ||
                       ipAddress.Equals(IPAddress.IPv6Loopback) ||
                       ipAddress.IsIPv6Multicast;
            }

            return false;
        }

        private static string? NormalizeCountryCode(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var code = value.Trim().ToUpperInvariant();
            if (code is "XX" or "T1")
            {
                return null;
            }

            return code.Length is >= 2 and <= 3 ? code : null;
        }

        private static string ResolveCountryName(string countryCode)
        {
            try
            {
                return new System.Globalization.RegionInfo(countryCode).EnglishName;
            }
            catch
            {
                return countryCode;
            }
        }
    }

    public sealed record GeoIpCountryResult(string? CountryCode, string? CountryName, string? Source, string? IpAddress)
    {
        public static GeoIpCountryResult Empty { get; } = new(null, null, null, null);
    }
}
