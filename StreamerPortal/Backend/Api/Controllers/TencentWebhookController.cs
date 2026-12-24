using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [Route("api/webhooks/tencent")]
    [ApiController]
    public class TencentWebhookController : ControllerBase
    {
        private readonly IStreamSessionRepository _streamSessionRepository;
        private readonly string _token;
        private readonly ILogger<TencentWebhookController> _logger;

        public TencentWebhookController(IStreamSessionRepository streamSessionRepository, IConfiguration configuration, ILogger<TencentWebhookController> logger)
        {
            _streamSessionRepository = streamSessionRepository;
            _token = configuration["TencentCloud:WebhookToken"] ?? string.Empty;
            _logger = logger;
        }

        [HttpPost("css")]
        public async Task<IActionResult> HandleCssWebhook()
        {
            if (!string.IsNullOrWhiteSpace(_token))
            {
                var provided = Request.Headers["X-Webhook-Token"].ToString();
                if (string.IsNullOrWhiteSpace(provided))
                {
                    provided = Request.Headers["X-Tencent-Token"].ToString();
                }

                if (string.IsNullOrWhiteSpace(provided))
                {
                    provided = Request.Query["token"].ToString();
                }

                if (string.IsNullOrWhiteSpace(provided))
                {
                    var auth = Request.Headers["Authorization"].ToString();
                    if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        provided = auth.Substring("Bearer ".Length).Trim();
                    }
                }

                if (!string.Equals(provided, _token, StringComparison.Ordinal))
                {
                    _logger.LogWarning("Tencent webhook token mismatch.");
                    return Unauthorized();
                }
            }

            string body;
            using (var reader = new StreamReader(Request.Body))
            {
                body = await reader.ReadToEndAsync();
            }

            if (string.IsNullOrWhiteSpace(body))
            {
                return BadRequest(new { message = "Empty body." });
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(body);
            }
            catch
            {
                return BadRequest(new { message = "Invalid JSON." });
            }

            using (doc)
            {
                var root = doc.RootElement;
                var rawStreamName = GetString(root, "streamName") ??
                                 GetString(root, "stream_name") ??
                                 GetString(root, "stream_id") ??
                                 GetString(root, "streamid");

                if (string.IsNullOrWhiteSpace(rawStreamName))
                {
                    return BadRequest(new { message = "Missing streamName." });
                }

                var streamName = NormalizeStreamName(rawStreamName);

                var eventType = GetString(root, "event_type") ??
                                GetString(root, "eventType") ??
                                GetString(root, "type");

                var eventTime = GetInt64(root, "event_time") ??
                                GetInt64(root, "eventTime") ??
                                GetInt64(root, "timestamp") ??
                                GetInt64(root, "time");

                var eventUtc = ToUtc(eventTime);

                var kind = NormalizeEventType(eventType);
                if (kind == "start")
                {
                    var updated = await _streamSessionRepository.TryMarkLiveAsync(streamName, eventUtc);
                    if (!updated)
                    {
                        _logger.LogWarning("Tencent webhook start: stream not found or not updated. rawStreamName={RawStreamName} normalized={StreamName}", rawStreamName, streamName);
                    }
                    return Ok(new { ok = true, action = "live", updated });
                }

                if (kind == "end")
                {
                    var updated = await _streamSessionRepository.TryMarkEndAsync(streamName, eventUtc);
                    if (!updated)
                    {
                        _logger.LogWarning("Tencent webhook end: stream not found or not updated. rawStreamName={RawStreamName} normalized={StreamName}", rawStreamName, streamName);
                    }
                    return Ok(new { ok = true, action = "end", updated });
                }

                return Ok(new { ok = true, ignored = true });
            }
        }

        private static string? GetString(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }

            return value.ToString();
        }

        private static long? GetInt64(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n))
            {
                return n;
            }

            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var s))
            {
                return s;
            }

            return null;
        }

        private static DateTime ToUtc(long? epochOrNull)
        {
            if (!epochOrNull.HasValue || epochOrNull.Value <= 0)
            {
                return DateTime.UtcNow;
            }

            var epoch = epochOrNull.Value;
            if (epoch > 1000000000000)
            {
                return DateTimeOffset.FromUnixTimeMilliseconds(epoch).UtcDateTime;
            }

            return DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
        }

        private static string NormalizeEventType(string? eventType)
        {
            if (string.IsNullOrWhiteSpace(eventType))
            {
                return string.Empty;
            }

            var v = eventType.Trim().ToLowerInvariant();

            if (v == "1" || v.Contains("start", StringComparison.Ordinal) || v.Contains("publish", StringComparison.Ordinal) || v.Contains("push", StringComparison.Ordinal))
            {
                return "start";
            }

            if (v == "0" || v.Contains("end", StringComparison.Ordinal) || v.Contains("stop", StringComparison.Ordinal) || v.Contains("unpublish", StringComparison.Ordinal) || v.Contains("interrupt", StringComparison.Ordinal))
            {
                return "end";
            }

            return v;
        }

        private static string NormalizeStreamName(string streamName)
        {
            var v = streamName.Trim();
            var q = v.IndexOf('?', StringComparison.Ordinal);
            if (q >= 0)
            {
                v = v.Substring(0, q);
            }

            var slash = v.LastIndexOf('/');
            if (slash >= 0 && slash < v.Length - 1)
            {
                v = v.Substring(slash + 1);
            }

            return v.Trim();
        }
    }
}
