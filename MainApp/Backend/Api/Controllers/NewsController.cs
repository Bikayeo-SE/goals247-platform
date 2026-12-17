using System;
using System.Threading.Tasks;
using MainApp.Application.Localization;
using MainApp.Application.Options;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/news")]
    public sealed class NewsController : ControllerBase
    {
        private readonly NewsService _newsService;
        private readonly IOptions<NewsOptions> _options;

        public NewsController(NewsService newsService, IOptions<NewsOptions> options)
        {
            _newsService = newsService;
            _options = options;
        }

        [HttpGet]
        [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetNews(
            [FromQuery] string? language = null,
            [FromQuery] string status = "done",
            [FromQuery] int limit = 20,
            [FromQuery] DateTime? before = null,
            [FromQuery] string? tag = null)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            var lang = SupportedLanguages.Normalize(language);
            if (lang == null) return BadRequest(new { Error = "Invalid language." });

            status = (status ?? "done").Trim().Trim('`', '"', '\'').ToLowerInvariant();
            // Default is "done". For public API we only allow fetching "done".
            if (status != "done")
            {
                return BadRequest(new { Error = "Invalid status. Allowed: done." });
            }

            var result = await _newsService.GetNewsAsync(lang, status, limit, before, tag);
            return Ok(result);
        }

        [HttpGet("tags")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetTopTags([FromQuery] string? language = null, [FromQuery] int limit = 20)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            var lang = SupportedLanguages.Normalize(language);
            if (lang == null) return BadRequest(new { Error = "Invalid language." });

            var items = await _newsService.GetTopTagsAsync(lang, limit);
            return Ok(new { Items = items });
        }

        [HttpGet("{id}")]
        [ResponseCache(Duration = 600, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetById([FromRoute] string id)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            if (string.IsNullOrWhiteSpace(id)) return BadRequest();

            var item = await _newsService.GetByIdAsync(id);
            if (item == null) return NotFound();
            return Ok(item);
        }

        [HttpGet("rss")]
        [ResponseCache(Duration = 300, VaryByQueryKeys = new[] { "*" })]
        public async Task<IActionResult> GetRssFeed([FromQuery] string? language = null, [FromQuery] int limit = 50)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            var lang = SupportedLanguages.Normalize(language) ?? "en";

            var news = await _newsService.GetNewsAsync(lang, "done", limit, null, null);
            var scheme = Request.Headers["X-Forwarded-Proto"].ToString();
            if (string.IsNullOrEmpty(scheme)) scheme = Request.Scheme ?? "https";
            var host = Request.Headers["X-Forwarded-Host"].ToString();
            if (string.IsNullOrEmpty(host)) host = Request.Host.Value;
            if (string.IsNullOrEmpty(host) || host.Contains("mainapp_backend") || host.Contains("localhost:8080"))
            {
                host = "goals247.net";
            }
            var baseUrl = $"{scheme}://{host}";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<rss version=\"2.0\" xmlns:atom=\"http://www.w3.org/2005/Atom\">");
            sb.AppendLine("  <channel>");
            sb.AppendLine($"    <title>Goals 24/7 - Football News</title>");
            sb.AppendLine($"    <link>{baseUrl}/{lang}</link>");
            sb.AppendLine($"    <description>Latest football news and updates from Goals 24/7</description>");
            sb.AppendLine($"    <language>{lang}</language>");
            sb.AppendLine($"    <lastBuildDate>{DateTime.UtcNow:ddd, dd MMM yyyy HH:mm:ss} +0000</lastBuildDate>");
            sb.AppendLine($"    <atom:link href=\"{baseUrl}/api/v1/news/rss?language={lang}\" rel=\"self\" type=\"application/rss+xml\" />");

            foreach (var article in news.Items)
            {
                if (string.IsNullOrWhiteSpace(article.Id)) continue;
                var safeId = Uri.EscapeDataString(article.Id);
                var articleUrl = $"{baseUrl}/{lang}/news/{safeId}";
                var pubDate = article.PublishedAt > DateTime.MinValue
                    ? article.PublishedAt.ToString("ddd, dd MMM yyyy HH:mm:ss") + " +0000"
                    : DateTime.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss") + " +0000";
                var imagePath = $"/api/v1/news/{safeId}/image";

                sb.AppendLine("    <item>");
                sb.AppendLine($"      <title>{System.Security.SecurityElement.Escape(article.Title ?? "")}</title>");
                sb.AppendLine($"      <link>{articleUrl}</link>");
                sb.AppendLine($"      <guid isPermaLink=\"false\">{article.Id}</guid>");
                sb.AppendLine($"      <pubDate>{pubDate}</pubDate>");
                sb.AppendLine($"      <description>{System.Security.SecurityElement.Escape(article.Excerpt ?? article.ContentText?.Substring(0, 200) ?? "")}</description>");
                if (!string.IsNullOrWhiteSpace(article.ImageUrl))
                {
                    sb.AppendLine($"      <enclosure url=\"{baseUrl}{imagePath}\" type=\"image/jpeg\" />");
                }
                sb.AppendLine("    </item>");
            }

            sb.AppendLine("  </channel>");
            sb.AppendLine("</rss>");

            return Content(sb.ToString(), "application/xml", System.Text.Encoding.UTF8);
        }
    }
}
