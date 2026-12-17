using Domain.Entities;
using Application.Interfaces;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class TrackingController : ControllerBase
    {
        private const string TrackingSecretHeader = "X-Tracking-Secret";
        private static readonly HashSet<string> AllowedEventTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "session_start",
            "page_view",
            "heartbeat",
            "session_end"
        };

        private readonly ITrackingEventRepository _trackingEventRepository;
        private readonly GeoIpCountryResolver _geoIpCountryResolver;
        private readonly IConfiguration _configuration;

        public TrackingController(
            ITrackingEventRepository trackingEventRepository,
            GeoIpCountryResolver geoIpCountryResolver,
            IConfiguration configuration)
        {
            _trackingEventRepository = trackingEventRepository;
            _geoIpCountryResolver = geoIpCountryResolver;
            _configuration = configuration;
        }

        public sealed class TrackEventRequest
        {
            public string? VisitorId { get; set; }
            public string? SessionId { get; set; }
            public string? EventType { get; set; }
            public string? Path { get; set; }
            public string? Referrer { get; set; }
        }

        [HttpPost("events")]
        public async Task<IActionResult> TrackEvent([FromBody] TrackEventRequest? request)
        {
            var expectedSecret =
                _configuration["Tracking:SharedSecret"] ??
                Environment.GetEnvironmentVariable("TRACKING_SHARED_SECRET");
            if (string.IsNullOrWhiteSpace(expectedSecret))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Tracking shared secret is not configured." });
            }

            var receivedSecret = Request.Headers[TrackingSecretHeader].ToString();
            if (!string.Equals(receivedSecret, expectedSecret, StringComparison.Ordinal))
            {
                return Unauthorized(new { message = "Unauthorized tracking request." });
            }

            if (request == null)
            {
                return BadRequest(new { message = "Request body is required." });
            }

            var visitorId = Normalize(request.VisitorId, 120);
            var sessionId = Normalize(request.SessionId, 120);
            var eventType = Normalize(request.EventType, 40)?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(visitorId) || string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(eventType))
            {
                return BadRequest(new { message = "visitorId, sessionId and eventType are required." });
            }

            if (!AllowedEventTypes.Contains(eventType))
            {
                return BadRequest(new { message = "Unsupported eventType." });
            }

            var geo = _geoIpCountryResolver.Resolve(HttpContext);
            var trackingEvent = new TrackingEvent
            {
                VisitorId = visitorId,
                SessionId = sessionId,
                EventType = eventType,
                SourceApp = "mainapp",
                Path = NormalizePath(request.Path),
                Referrer = Normalize(request.Referrer, 300),
                UserAgent = Normalize(Request.Headers.UserAgent.ToString(), 300),
                CountryCode = geo.CountryCode,
                CountryName = geo.CountryName,
                GeoSource = geo.Source,
                IsAuthenticated = User?.Identity?.IsAuthenticated == true,
                UserRole = Normalize(User?.FindFirstValue(ClaimTypes.Role), 40),
                Username = Normalize(User?.FindFirstValue(ClaimTypes.Name), 120),
                CreatedAtUtc = DateTime.UtcNow
            };

            await _trackingEventRepository.CreateAsync(trackingEvent);
            return Ok(new { ok = true });
        }

        private static string? Normalize(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
        }

        private static string? NormalizePath(string? value)
        {
            var normalized = Normalize(value, 240);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return null;
            }

            var withoutFragment = normalized.Split('#')[0];
            return withoutFragment.Length <= 240 ? withoutFragment : withoutFragment[..240];
        }
    }
}
