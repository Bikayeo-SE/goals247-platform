using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MainApp.Api.Services;
using System.Net;
using System.Text;
using System.Text.Json;

namespace MainApp.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class TrackingController : ControllerBase
    {
        private const string TrackingSecretHeader = "X-Tracking-Secret";
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TrackingController> _logger;
        private readonly TrackingForwardStatusStore _statusStore;

        public TrackingController(
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            ILogger<TrackingController> logger,
            TrackingForwardStatusStore statusStore)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
            _statusStore = statusStore;
        }

        public sealed class TrackEventRequest
        {
            public string? VisitorId { get; set; }
            public string? SessionId { get; set; }
            public string? EventType { get; set; }
            public string? Path { get; set; }
            public string? Referrer { get; set; }
        }

        [HttpGet("status")]
        public IActionResult GetStatus()
        {
            var trackingSecret =
                _configuration["Tracking:SharedSecret"] ??
                Environment.GetEnvironmentVariable("TRACKING_SHARED_SECRET");
            var receivedSecret = Request.Headers[TrackingSecretHeader].ToString();
            if (string.IsNullOrWhiteSpace(trackingSecret) || !string.Equals(receivedSecret, trackingSecret, StringComparison.Ordinal))
            {
                return Unauthorized(new { message = "Unauthorized tracking status request." });
            }

            var forwardUrl =
                _configuration["Tracking:ForwardUrl"] ??
                Environment.GetEnvironmentVariable("TRACKING_FORWARD_URL");
            var snapshot = _statusStore.GetSnapshot();

            return Ok(new
            {
                state = snapshot.State,
                forwardUrlConfigured = !string.IsNullOrWhiteSpace(forwardUrl),
                sharedSecretConfigured = !string.IsNullOrWhiteSpace(trackingSecret),
                lastUpdatedUtc = snapshot.LastUpdatedUtc,
                lastAttemptUtc = snapshot.LastAttemptUtc,
                lastSuccessUtc = snapshot.LastSuccessUtc,
                consecutiveFailures = snapshot.ConsecutiveFailures,
                lastFailureReason = snapshot.LastFailureReason
            });
        }

        [HttpPost("events")]
        public async Task<IActionResult> TrackEvent([FromBody] TrackEventRequest? request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                return BadRequest(new { message = "Request body is required." });
            }

            var forwardUrl =
                _configuration["Tracking:ForwardUrl"] ??
                Environment.GetEnvironmentVariable("TRACKING_FORWARD_URL");
            var trackingSecret =
                _configuration["Tracking:SharedSecret"] ??
                Environment.GetEnvironmentVariable("TRACKING_SHARED_SECRET");

            if (string.IsNullOrWhiteSpace(forwardUrl))
            {
                _logger.LogWarning("Tracking forward skipped because Tracking:ForwardUrl is not configured.");
                _statusStore.MarkSkipped("forward_url_not_configured");
                return Accepted(new { ok = false, skipped = true, reason = "tracking-forward-url-not-configured" });
            }

            if (string.IsNullOrWhiteSpace(trackingSecret))
            {
                _logger.LogError("Tracking forward blocked because Tracking:SharedSecret is not configured.");
                _statusStore.MarkFailure("shared_secret_not_configured");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { ok = false, reason = "tracking-shared-secret-not-configured" });
            }

            var payload = new TrackEventRequest
            {
                VisitorId = request.VisitorId,
                SessionId = request.SessionId,
                EventType = request.EventType,
                Path = request.Path,
                Referrer = request.Referrer
            };

            var client = _httpClientFactory.CreateClient();
            using var message = new HttpRequestMessage(HttpMethod.Post, forwardUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            message.Headers.TryAddWithoutValidation(TrackingSecretHeader, trackingSecret);

            var userAgent = Request.Headers[HeaderNames.UserAgent].ToString();
            if (!string.IsNullOrWhiteSpace(userAgent))
            {
                message.Headers.TryAddWithoutValidation(HeaderNames.UserAgent, userAgent);
            }

            var forwardedFor = GetForwardedFor();
            if (!string.IsNullOrWhiteSpace(forwardedFor))
            {
                message.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
            }

            foreach (var headerName in new[] { "CF-Connecting-IP", "True-Client-IP", "X-Real-IP", "CF-IPCountry", "X-Vercel-IP-Country", "CloudFront-Viewer-Country", "X-AppEngine-Country" })
            {
                var value = Request.Headers[headerName].ToString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    message.Headers.TryAddWithoutValidation(headerName, value);
                }
            }

            using var response = await client.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _statusStore.MarkFailure($"forward_status_{(int)response.StatusCode}");
                _logger.LogWarning(
                    "Tracking forward failed with status {StatusCode} for event {EventType} path {Path}.",
                    (int)response.StatusCode,
                    request.EventType,
                    request.Path);
                return StatusCode((int)response.StatusCode, new { message = "Unable to forward tracking event." });
            }

            _statusStore.MarkSuccess();
            return Ok(new { ok = true });
        }

        private string? GetForwardedFor()
        {
            var existing = Request.Headers["X-Forwarded-For"].ToString();
            var remoteIp = NormalizeIp(HttpContext.Connection.RemoteIpAddress);
            var remote = remoteIp?.ToString();

            if (string.IsNullOrWhiteSpace(existing))
            {
                return remote;
            }

            if (string.IsNullOrWhiteSpace(remote))
            {
                return existing;
            }

            return $"{existing}, {remote}";
        }

        private static IPAddress? NormalizeIp(IPAddress? ipAddress)
        {
            if (ipAddress == null)
            {
                return null;
            }

            return ipAddress.IsIPv4MappedToIPv6 ? ipAddress.MapToIPv4() : ipAddress;
        }
    }
}
