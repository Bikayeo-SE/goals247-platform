using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/sitemap")]
    public sealed class SitemapController : ControllerBase
    {
        private readonly IFixtureRepository _fixtureRepository;
        private readonly INewsArticleRepository _newsRepository;
        private readonly ITeamRepository _teamRepository;
        private readonly IPlayerRepository _playerRepository;

        private static readonly string[] Locales = new[] { "en", "vi", "zh", "th" };

        public SitemapController(
            IFixtureRepository fixtureRepository,
            INewsArticleRepository newsRepository,
            ITeamRepository teamRepository,
            IPlayerRepository playerRepository)
        {
            _fixtureRepository = fixtureRepository;
            _newsRepository = newsRepository;
            _teamRepository = teamRepository;
            _playerRepository = playerRepository;
        }

        [HttpGet]
        [HttpGet("/sitemap.xml")]
        [Produces("application/xml")]
        [ResponseCache(Duration = 3600)] // Cache for 1 hour
        public async Task<IActionResult> GetSitemap()
        {
            var scheme = Request.Headers["X-Forwarded-Proto"].ToString();
            if (string.IsNullOrEmpty(scheme)) scheme = Request.Scheme ?? "https";

            var host = Request.Headers["X-Forwarded-Host"].ToString();
            if (string.IsNullOrEmpty(host)) host = Request.Host.Value;

            if (string.IsNullOrEmpty(host) || host.Contains("mainapp_backend") || host.Contains("localhost:8080"))
            {
                host = "goals247.net"; // default fallback for docker/internal hosts
            }

            var baseUrl = $"{scheme}://{host}";
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\">");

            // 1. Static Routes
            var staticPaths = new[]
            {
                "",
                "/matches",
                "/standings",
                "/oracle",
                "/livestream",
                "/teams",
                "/world-cup/overview",
                "/world-cup/schedule",
                "/world-cup/groups",
                "/world-cup/bracket",
                "/world-cup/teams"
            };
            foreach (var path in staticPaths)
            {
                AddUrlWithAlternates(sb, baseUrl, path, "0.9", "daily");
            }

            // 2. News Articles (fetch latest 200 done news)
            try
            {
                var news = await _newsRepository.GetLatestDoneAsync(200);
                foreach (var article in news)
                {
                    if (string.IsNullOrWhiteSpace(article.Id)) continue;
                    var safeId = Uri.EscapeDataString(article.Id);
                    var path = $"/news/{safeId}";
                    AddUrlWithAlternates(sb, baseUrl, path, "0.6", "weekly", article.UpdatedAt);
                }
            }
            catch
            {
                // Partial recovery
            }

            // 3. Fixtures (past 14 days and next 14 days)
            try
            {
                var now = DateTime.UtcNow;
                var fixtures = await _fixtureRepository.GetByDateRangeAsync(now.AddDays(-14), now.AddDays(14));
                foreach (var fixture in fixtures)
                {
                    AddUrlWithAlternates(sb, baseUrl, $"/match/{fixture.Id}", "0.7", "weekly");
                    if (fixture.Status == "NS" || fixture.Status == "TBD")
                    {
                        AddUrlWithAlternates(sb, baseUrl, $"/oracle/{fixture.Id}", "0.7", "daily");
                    }
                }
            }
            catch
            {
            }

            // 4. Teams
            try
            {
                var teams = await _teamRepository.GetAllAsync();
                foreach (var team in teams)
                {
                    AddUrlWithAlternates(sb, baseUrl, $"/teams/{team.Id}", "0.5", "weekly");
                }
            }
            catch
            {
            }

            // 5. Players (top 300)
            try
            {
                var players = await _playerRepository.GetTopAsync(300);
                foreach (var player in players)
                {
                    AddUrlWithAlternates(sb, baseUrl, $"/players/{player.Id}", "0.4", "monthly");
                }
            }
            catch
            {
            }

            sb.AppendLine("</urlset>");

            return Content(sb.ToString(), "application/xml", Encoding.UTF8);
        }

        private static void AddUrlWithAlternates(
            StringBuilder sb,
            string baseUrl,
            string path,
            string priority,
            string changeFreq,
            DateTime? lastMod = null)
        {
            foreach (var locale in Locales)
            {
                var fullUrl = $"{baseUrl}/{locale}{path}";
                sb.AppendLine("  <url>");
                sb.AppendLine($"    <loc>{fullUrl}</loc>");

                if (lastMod.HasValue)
                {
                    sb.AppendLine($"    <lastmod>{lastMod.Value.ToString("yyyy-MM-dd")}</lastmod>");
                }
                
                // alternates
                foreach (var altLocale in Locales)
                {
                    var altUrl = $"{baseUrl}/{altLocale}{path}";
                    sb.AppendLine($"    <xhtml:link rel=\"alternate\" hreflang=\"{altLocale}\" href=\"{altUrl}\" />");
                }
                sb.AppendLine($"    <xhtml:link rel=\"alternate\" hreflang=\"x-default\" href=\"{baseUrl}/en{path}\" />");
                
                sb.AppendLine($"    <changefreq>{changeFreq}</changefreq>");
                sb.AppendLine($"    <priority>{priority}</priority>");
                sb.AppendLine("  </url>");
            }
        }
    }
}
