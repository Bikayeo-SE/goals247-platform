using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/srs")]
    public class SrsCallbackController : ControllerBase
    {
        private readonly IStreamSessionRepository _repo;
        private readonly ILogger<SrsCallbackController> _logger;

        public SrsCallbackController(IStreamSessionRepository repo, ILogger<SrsCallbackController> logger)
        {
            _repo = repo;
            _logger = logger;
        }

        [HttpPost("callback")]
        public async Task<IActionResult> Callback()
        {
            string body;
            using (var reader = new StreamReader(Request.Body))
                body = await reader.ReadToEndAsync();

            var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var action = root.TryGetProperty("action", out var a) ? a.GetString() : null;
            var stream = root.TryGetProperty("stream", out var s) ? s.GetString() : null;
            var eventTime = DateTime.UtcNow;
            if (root.TryGetProperty("time", out var t) && t.TryGetInt64(out var secs))
                eventTime = DateTimeOffset.FromUnixTimeSeconds(secs).UtcDateTime;

            if (string.IsNullOrWhiteSpace(stream))
                return Ok(0);

            if (action == "on_publish")
            {
                var ok = await _repo.TryMarkLiveAsync(stream, eventTime);
                _logger.LogInformation("SRS publish: stream={Stream} ok={Ok}", stream, ok);
            }
            else if (action == "on_unpublish")
            {
                var ok = await _repo.TryMarkEndAsync(stream, eventTime);
                _logger.LogInformation("SRS unpublish: stream={Stream} ok={Ok}", stream, ok);
            }

            // SRS requires HTTP 200 with an integer != 0 to allow publish
            return Ok(0);
        }
    }
}
