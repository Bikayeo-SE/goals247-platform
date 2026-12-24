using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/news")]
    public sealed class NewsImageController : ControllerBase
    {
        private static readonly Regex ImgSrcRegex = new("<img[^>]+src=[\"'](?<url>[^\"']+)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex OgImageTagRegex = new("<meta[^>]+(?:property|name)=[\"'](?:og:image|twitter:image)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex ContentAttrRegex = new("content=[\"'](?<url>[^\"']+)[\"']", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly byte[] TransparentPng1x1 = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5pD2sAAAAASUVORK5CYII=");

        private const int MaxImageBytes = 5_000_000; // 5MB
        private const int MaxRedirectHops = 5;

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IRedisCacheService _redisCache;
        private readonly INewsArticleRepository _newsRepository;
        private readonly IOptions<NewsOptions> _options;

        public NewsImageController(
            IHttpClientFactory httpClientFactory,
            IRedisCacheService redisCache,
            INewsArticleRepository newsRepository,
            IOptions<NewsOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _redisCache = redisCache;
            _newsRepository = newsRepository;
            _options = options;
        }

        [HttpGet("{id}/image")]
        public async Task<IActionResult> GetImage([FromRoute] string id)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            if (string.IsNullOrWhiteSpace(id)) return BadRequest();

            var cacheKey = $"news:image:{id}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var idx = cached.IndexOf('|');
                if (idx > 0)
                {
                    var ct = cached.Substring(0, idx);
                    var b64 = cached.Substring(idx + 1);
                    try
                    {
                        var bytes = Convert.FromBase64String(b64);
                        Response.Headers.CacheControl = "public,max-age=3600";
                        return File(bytes, ct);
                    }
                    catch
                    {
                    }
                }
            }

            var article = await _newsRepository.GetByIdAsync(id);
            if (article == null) return NotFound();

            var imageUrl = NormalizeUrl(article.ImageUrl);
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                imageUrl = await TryExtractImageFromArticleAsync(NormalizeUrl(article.Url));
            }

            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                Response.Headers.CacheControl = "public,max-age=60";
                return File(TransparentPng1x1, "image/png");
            }

            var (bytesFetched, contentType) = await TryFetchImageBytesAsync(imageUrl);
            if (bytesFetched == null || bytesFetched.Length == 0)
            {
                Response.Headers.CacheControl = "public,max-age=60";
                return File(TransparentPng1x1, "image/png");
            }

            var payload = $"{contentType}|{Convert.ToBase64String(bytesFetched)}";
            await _redisCache.SetStringAsync(cacheKey, payload, TimeSpan.FromHours(6));

            Response.Headers.CacheControl = "public,max-age=3600";
            return File(bytesFetched, contentType);
        }

        [HttpGet("image-proxy")]
        public async Task<IActionResult> GetImageProxy([FromQuery] string url)
        {
            if (!_options.Value.FeatureFlags.Enabled) return NotFound();
            url = NormalizeUrl(url) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(url)) return BadRequest();

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return BadRequest();
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return BadRequest();
            if (string.IsNullOrWhiteSpace(uri.Host)) return BadRequest();
            if (!string.IsNullOrEmpty(uri.UserInfo)) return BadRequest();

            var allowed = await IsAllowedRemoteHostAsync(uri.Host);
            if (!allowed) return BadRequest();

            var cacheKey = $"imgproxy:{ComputeSha256Hex(url)}";
            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var idx = cached.IndexOf('|');
                if (idx > 0)
                {
                    var ct = cached.Substring(0, idx);
                    var b64 = cached.Substring(idx + 1);
                    try
                    {
                        var bytes = Convert.FromBase64String(b64);
                        Response.Headers.CacheControl = "public,max-age=3600";
                        return File(bytes, ct);
                    }
                    catch
                    {
                    }
                }
            }

            var (bytesFetched, contentType) = await TryFetchImageBytesAsync(url);
            if (bytesFetched == null || bytesFetched.Length == 0)
            {
                Response.Headers.CacheControl = "public,max-age=60";
                return File(TransparentPng1x1, "image/png");
            }

            var payload = $"{contentType}|{Convert.ToBase64String(bytesFetched)}";
            await _redisCache.SetStringAsync(cacheKey, payload, TimeSpan.FromHours(6));

            Response.Headers.CacheControl = "public,max-age=3600";
            return File(bytesFetched, contentType);
        }

        private async Task<string?> TryExtractImageFromArticleAsync(string? articleUrl)
        {
            if (string.IsNullOrWhiteSpace(articleUrl)) return null;
            if (!Uri.TryCreate(articleUrl, UriKind.Absolute, out _)) return null;

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var client = _httpClientFactory.CreateClient();
                using var req = new HttpRequestMessage(HttpMethod.Get, articleUrl);
                req.Headers.TryAddWithoutValidation("User-Agent", "MainApp-NewsImageProxy/1.0");
                req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");

                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (!resp.IsSuccessStatusCode) return null;

                var html = await resp.Content.ReadAsStringAsync(cts.Token);
                if (string.IsNullOrWhiteSpace(html)) return null;

                var tag = OgImageTagRegex.Match(html);
                if (tag.Success)
                {
                    var content = ContentAttrRegex.Match(tag.Value);
                    if (content.Success)
                    {
                        var img = NormalizeUrl(content.Groups["url"].Value);
                        if (!string.IsNullOrWhiteSpace(img)) return img;
                    }
                }

                foreach (Match m in ImgSrcRegex.Matches(html))
                {
                    var img = NormalizeUrl(m.Groups["url"].Value);
                    if (string.IsNullOrWhiteSpace(img)) continue;
                    if (img.Contains("static4style.duoduocdn.com", StringComparison.OrdinalIgnoreCase)) continue;
                    if (img.Contains("/logo", StringComparison.OrdinalIgnoreCase)) continue;
                    if (img.Contains("policy_icon", StringComparison.OrdinalIgnoreCase)) continue;
                    if (img.Contains("/bbsimg.", StringComparison.OrdinalIgnoreCase)) continue;
                    return img;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private async Task<(byte[]? Bytes, string ContentType)> TryFetchImageBytesAsync(string imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl)) return (null, "image/jpeg");

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var client = _httpClientFactory.CreateClient();

                var currentUrl = imageUrl;
                for (var hop = 0; hop < MaxRedirectHops; hop++)
                {
                    if (!Uri.TryCreate(currentUrl, UriKind.Absolute, out var uri))
                    {
                        return (null, "image/jpeg");
                    }

                    using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                    ApplyBrowserLikeHeaders(req, uri);

                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);

                    if (IsRedirect(resp.StatusCode) && resp.Headers.Location != null)
                    {
                        var next = resp.Headers.Location;
                        var nextUri = next.IsAbsoluteUri ? next : new Uri(uri, next);

                        // validate redirect target (SSRF safety)
                        if (!string.Equals(nextUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return (null, "image/jpeg");
                        if (string.IsNullOrWhiteSpace(nextUri.Host)) return (null, "image/jpeg");
                        if (!string.IsNullOrEmpty(nextUri.UserInfo)) return (null, "image/jpeg");
                        if (!await IsAllowedRemoteHostAsync(nextUri.Host)) return (null, "image/jpeg");

                        currentUrl = nextUri.ToString();
                        continue;
                    }

                    if (!resp.IsSuccessStatusCode)
                    {
                        // Many CDNs require browser-like headers; we already send them.
                        return (null, "image/jpeg");
                    }

                    var contentType = resp.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
                    var length = resp.Content.Headers.ContentLength;
                    if (length.HasValue && length.Value > MaxImageBytes) return (null, contentType);

                    await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                    using var ms = new MemoryStream();
                    var buffer = new byte[8192];
                    var total = 0;
                    while (true)
                    {
                        var read = await stream.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                        if (read <= 0) break;
                        total += read;
                        if (total > MaxImageBytes) return (null, contentType);
                        ms.Write(buffer, 0, read);
                    }

                    return (ms.ToArray(), contentType);
                }

                return (null, "image/jpeg");
            }
            catch
            {
                return (null, "image/jpeg");
            }
        }

        private static void ApplyBrowserLikeHeaders(HttpRequestMessage req, Uri uri)
        {
            // Browser-like UA to reduce 403 responses from CDNs
            req.Headers.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
            req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/apng,image/*,*/*;q=0.8");
            req.Headers.TryAddWithoutValidation("Accept-Language", "vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7");

            // Some CDNs check the referer
            var host = uri.Host.ToLowerInvariant();
            var referer = host.Contains("thanhnien.vn", StringComparison.OrdinalIgnoreCase)
                ? "https://thanhnien.vn/"
                : $"https://{uri.Host}/";

            req.Headers.Referrer = new Uri(referer);
            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        }

        private static bool IsRedirect(HttpStatusCode statusCode)
        {
            var code = (int)statusCode;
            return code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
        }

        private static async Task<bool> IsAllowedRemoteHostAsync(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return false;
            if (host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return false;

            if (IPAddress.TryParse(host, out var ipLiteral))
            {
                return !IsPrivateOrLoopback(ipLiteral);
            }

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var addresses = await Dns.GetHostAddressesAsync(host, cts.Token);
                if (addresses.Length == 0) return false;
                return addresses.All(a => !IsPrivateOrLoopback(a));
            }
            catch
            {
                return false;
            }
        }

        private static bool IsPrivateOrLoopback(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal) return true;
                if (ip.Equals(IPAddress.IPv6Loopback)) return true;
                return false;
            }

            var b = ip.GetAddressBytes();
            if (b.Length != 4) return true;

            if (b[0] == 10) return true;
            if (b[0] == 127) return true;
            if (b[0] == 169 && b[1] == 254) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 0) return true;

            return false;
        }

        private static string ComputeSha256Hex(string input)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }

        private static string? NormalizeUrl(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = WebUtility.HtmlDecode(input);
            input = input.Trim().Trim('`', '"', '\'');
            input = new string(input.Where(c => !char.IsControl(c)).ToArray());
            if (input.StartsWith("//", StringComparison.Ordinal))
            {
                input = "https:" + input;
            }
            return input;
        }
    }
}
