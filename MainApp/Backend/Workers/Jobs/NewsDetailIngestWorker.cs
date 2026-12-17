using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using MainApp.Domain.Entities;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public sealed class NewsDetailIngestWorker : BackgroundService
    {
        static NewsDetailIngestWorker()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        private static readonly Random Jitter = new();
        private static readonly Regex ScriptStyleRegex = new("<(script|style)[^>]*>[\\s\\S]*?<\\/\\1>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CommentRegex = new("<!--([\\s\\S]*?)-->", RegexOptions.Compiled);
        private static readonly Regex ArticleRegex = new("<article[^>]*>([\\s\\S]*?)<\\/article>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ParagraphRegex = new("<p[^>]*>([\\s\\S]*?)<\\/p>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BreakRegex = new("<br\\s*\\/?\\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex HtmlTagRegex = new("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);
        private static readonly Regex OgImageTagRegex = new("<meta[^>]+(?:property|name)=[\"'](?:og:image|twitter:image)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex ContentAttrRegex = new("content=[\"'](?<url>[^\"']+)[\"']", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex ImgSrcRegex = new("<img[^>]+src=[\"'](?<url>[^\"']+)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex Zhibo8ContentDivRegex = new("<div[^>]*class=[\"'][^\"']*\\bcontent\\b[^\"']*[\"'][^>]*>(?<html>[\\s\\S]*?)</div>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CctvContentVarRegex = new("var\\s+contentdate\\s*=\\s*'(?<html>[\\s\\S]*?)';", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MetaCharsetRegex = new("charset\\s*=\\s*['\\\"]?(?<cs>[a-zA-Z0-9\\-_:]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly ILogger<NewsDetailIngestWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly NewsDetailIngestWorkerOptions _options;
        private readonly NewsOptions _newsOptions;

        public NewsDetailIngestWorker(
            ILogger<NewsDetailIngestWorker> logger,
            IServiceProvider serviceProvider,
            IHttpClientFactory httpClientFactory,
            IOptions<NewsDetailIngestWorkerOptions> options,
            IOptions<NewsOptions> newsOptions)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _httpClientFactory = httpClientFactory;
            _options = options.Value;
            _newsOptions = newsOptions.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("NewsDetailIngestWorker is starting.");

            if (!_options.Enabled)
            {
                _logger.LogInformation("NewsDetailIngestWorker is disabled in configuration.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                await Task.Delay(_options.StartupDelay, stoppingToken);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "NewsDetailIngestWorker run failed.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "NewsDetailIngestWorker", "OuterLoop", ex);
                }

                await Task.Delay(_options.Interval, stoppingToken);
            }
        }

        private async Task RunOnceAsync(CancellationToken stoppingToken)
        {
            using var scope = _serviceProvider.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<INewsArticleRepository>();

            // Take a larger pool to avoid starvation when one language (e.g. zh) pushes too many new articles
            // and the others (vi/th/en) would never be processed.
            var poolSize = Math.Clamp(_options.MaxItemsPerRun * 4, _options.MaxItemsPerRun, 200);
            var candidates = (await repo.GetNewForDetailAsync(poolSize, _options.MaxAttemptCount)).ToList();
            if (candidates.Count == 0) return;

            // Pick round-robin by language so every run has a chance to process each language.
            candidates = SelectRoundRobinByLanguage(candidates, _options.MaxItemsPerRun).ToList();
            if (candidates.Count == 0) return;

            _logger.LogInformation("NewsDetailIngestWorker processing {Count} NEW articles.", candidates.Count);

            var done = 0;
            var failed = 0;

            foreach (var item in candidates)
            {
                if (stoppingToken.IsCancellationRequested) break;

                var now = DateTime.UtcNow;
                var sw = Stopwatch.StartNew();

                try
                {
                    var normalizedUrl = NewsIngestParser.NormalizeUrl(item.Url) ?? item.Url;
                    var host = Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri) ? uri.Host : "unknown";

                    var html = await FetchHtmlWithRetryAsync(normalizedUrl, stoppingToken);
                    var (content, images, blocks) = ExtractForHost(host, normalizedUrl, html, _options.MaxContentLength, _options.MaxImagesPerArticle, _newsOptions.AllowedVideoHosts);
                    var cover = PickCoverImage(item.ImageUrl, html, images);

                    if (string.IsNullOrWhiteSpace(content) || content.Length < _options.MinContentLength)
                    {
                        var reason = BuildReason(
                            host,
                            normalizedUrl,
                            "content too short",
                            content?.Length ?? 0,
                            images.Count,
                            null);
                        _logger.LogInformation(
                            "NewsDetailIngestWorker content too short id={Id} host={Host} len={Len} imgs={Imgs} url={Url}.",
                            item.Id,
                            host,
                            content?.Length ?? 0,
                            images.Count,
                            normalizedUrl);
                        await RecordFailureAsync(repo, item, reason, now);
                        failed++;
                        continue;
                    }

                    await repo.MarkDoneAsync(item.Id, content, images, blocks, cover, now);
                    done++;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogInformation(ex, "NewsDetailIngestWorker failed id={Id} url={Url}.", item.Id, item.Url);
                    var reason = BuildReason(host: null, url: item.Url, message: ex.GetType().Name, len: null, imgs: null, ex: ex);
                    await RecordFailureAsync(repo, item, reason, now);
                    failed++;
                }
                finally
                {
                    sw.Stop();
                    if (_options.PerItemDelayMs > 0)
                    {
                        var jitter = Jitter.Next(0, 150);
                        await Task.Delay(_options.PerItemDelayMs + jitter, stoppingToken);
                    }
                }
            }

            _logger.LogInformation("NewsDetailIngestWorker completed: done={Done} failed={Failed}.", done, failed);
        }

        private static IEnumerable<MainApp.Domain.Entities.NewsArticle> SelectRoundRobinByLanguage(
            IEnumerable<MainApp.Domain.Entities.NewsArticle> items,
            int take)
        {
            take = Math.Clamp(take, 1, 200);

            // Normalize language; legacy/missing treated as zh.
            var byLang = items
                .GroupBy(x =>
                {
                    var lang = x.Language ?? string.Empty;
                    lang = lang.Trim().ToLowerInvariant();
                    return string.IsNullOrWhiteSpace(lang) ? "zh" : lang;
                })
                .ToDictionary(
                    g => g.Key,
                    g => new Queue<MainApp.Domain.Entities.NewsArticle>(g.OrderByDescending(x => x.PublishedAt)));

            // Prefer non-zh first so zh does not take every slot.
            var keys = byLang.Keys
                .OrderBy(k => string.Equals(k, "zh", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var selected = new List<MainApp.Domain.Entities.NewsArticle>(take);
            while (selected.Count < take)
            {
                var progressed = false;
                foreach (var key in keys)
                {
                    if (selected.Count >= take) break;
                    var q = byLang[key];
                    if (q.Count == 0) continue;
                    selected.Add(q.Dequeue());
                    progressed = true;
                }

                if (!progressed) break; // all queues empty
            }

            return selected;
        }

        private async Task RecordFailureAsync(INewsArticleRepository repo, MainApp.Domain.Entities.NewsArticle item, string reason, DateTime nowUtc)
        {
            var nextAttempt = (item.DetailAttemptCount <= 0 ? 0 : item.DetailAttemptCount) + 1;
            if (nextAttempt >= _options.MaxAttemptCount)
            {
                await repo.MarkDetailFailedAsync(item.Id, reason, nowUtc);
                return;
            }

            await repo.IncrementDetailAttemptAsync(item.Id, reason, nowUtc);
        }

        private static string BuildReason(string? host, string? url, string message, int? len, int? imgs, Exception? ex)
        {
            var parts = new List<string>();
            parts.Add(message);
            if (!string.IsNullOrWhiteSpace(host)) parts.Add($"host={host}");
            if (len.HasValue) parts.Add($"len={len.Value}");
            if (imgs.HasValue) parts.Add($"imgs={imgs.Value}");
            if (!string.IsNullOrWhiteSpace(url)) parts.Add($"url={url}");
            if (ex != null)
            {
                var msg = ex.Message;
                if (ex.InnerException != null) msg = $"{msg} | {ex.InnerException.GetType().Name}: {ex.InnerException.Message}";
                parts.Add(msg);
            }
            var s = string.Join(" | ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (s.Length > 800) s = s.Substring(0, 800);
            return s;
        }

        private async Task<string> FetchHtmlWithRetryAsync(string url, CancellationToken stoppingToken)
        {
            var attempt = 0;
            Exception? last = null;

            while (attempt <= _options.MaxRetries && !stoppingToken.IsCancellationRequested)
            {
                attempt++;
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    cts.CancelAfter(_options.RequestTimeout);

                    var client = _httpClientFactory.CreateClient();
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.TryAddWithoutValidation("User-Agent", "MainApp-NewsDetailIngest/1.0");
                    req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");

                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                    resp.EnsureSuccessStatusCode();

                    var bytes = await ReadWithLimitAsync(resp.Content, 2_000_000, cts.Token);
                    return DecodeHtml(bytes, resp.Content.Headers);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
                {
                    last = ex;
                    if (attempt > _options.MaxRetries) break;
                    var delay = ComputeRetryDelay(attempt, _options.RetryBaseDelay);
                    await Task.Delay(delay, stoppingToken);
                }
            }

            throw new InvalidOperationException($"HTML fetch failed after {attempt} attempts.", last);
        }

        private static async Task<byte[]> ReadWithLimitAsync(HttpContent content, int maxBytes, CancellationToken token)
        {
            await using var stream = await content.ReadAsStreamAsync(token);
            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            var total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer, 0, buffer.Length, token);
                if (read <= 0) break;
                total += read;
                if (total > maxBytes) break;
                ms.Write(buffer, 0, read);
            }
            return ms.ToArray();
        }

        private static string DecodeHtml(byte[] bytes, HttpContentHeaders headers)
        {
            var charset = headers.ContentType?.CharSet;
            var enc = TryGetEncoding(charset);

            if (enc == null)
            {
                var previewLen = Math.Min(bytes.Length, 4096);
                var preview = Encoding.ASCII.GetString(bytes, 0, previewLen);
                var m = MetaCharsetRegex.Match(preview);
                if (m.Success)
                {
                    enc = TryGetEncoding(m.Groups["cs"].Value);
                }
            }

            enc ??= Encoding.UTF8;
            return enc.GetString(bytes);
        }

        private static Encoding? TryGetEncoding(string? charset)
        {
            if (string.IsNullOrWhiteSpace(charset)) return null;
            charset = charset.Trim().Trim('\'', '"').ToLowerInvariant();
            try
            {
                return Encoding.GetEncoding(charset);
            }
            catch
            {
                return null;
            }
        }

        private static TimeSpan ComputeRetryDelay(int attempt, TimeSpan baseDelay)
        {
            var exp = Math.Pow(2, Math.Max(0, attempt - 1));
            var ms = Math.Min(30_000, baseDelay.TotalMilliseconds * exp);
            var jitterMs = Jitter.Next(0, 250);
            return TimeSpan.FromMilliseconds(ms + jitterMs);
        }

        private static (string Content, List<string> Images, List<NewsContentBlock> Blocks) ExtractForHost(
            string host,
            string url,
            string html,
            int maxLen,
            int maxImages,
            IReadOnlyCollection<string>? allowedVideoHosts)
        {
            if (string.IsNullOrWhiteSpace(html)) return (string.Empty, new List<string>(), new List<NewsContentBlock>());

            if (host.Contains("cctv.com", StringComparison.OrdinalIgnoreCase))
            {
                var m = CctvContentVarRegex.Match(html);
                if (m.Success)
                {
                    var frag = UnescapeJsString(m.Groups["html"].Value);
                    frag = WebUtility.HtmlDecode(frag);
                    var content = ExtractContentTextFromScope(frag, maxLen);
                    var images = ExtractImagesFromScope(frag, maxImages);
                    return (content, images, new List<NewsContentBlock>());
                }
            }

            if (host.Contains("zhibo8.com", StringComparison.OrdinalIgnoreCase))
            {
                var m = Zhibo8ContentDivRegex.Match(html);
                if (m.Success)
                {
                    var frag = m.Groups["html"].Value;
                    var content = ExtractContentTextFromScope(frag, maxLen);
                    var images = ExtractImagesFromScope(frag, maxImages);
                    return (content, images, new List<NewsContentBlock>());
                }
            }

            // Generic smart extractor for most sources
            var extracted = NewsSmartExtractor.Extract(url, host, html, maxLen, maxImages, allowedVideoHosts);
            return (extracted.Text, extracted.Images, extracted.Blocks);
        }

        private static string ExtractContentTextFromScope(string scope, int maxLen)
        {
            var paragraphs = new List<string>();
            foreach (Match m in ParagraphRegex.Matches(scope))
            {
                var p = m.Groups[1].Value;
                p = BreakRegex.Replace(p, "\n");
                p = HtmlTagRegex.Replace(p, " ");
                p = System.Net.WebUtility.HtmlDecode(p);
                p = WhitespaceRegex.Replace(p, " ").Trim();
                if (p.Length == 0) continue;
                paragraphs.Add(p);
                if (paragraphs.Count >= 200) break;
            }

            var text = paragraphs.Count > 0
                ? string.Join("\n\n", paragraphs)
                : WhitespaceRegex.Replace(System.Net.WebUtility.HtmlDecode(HtmlTagRegex.Replace(scope, " ")), " ").Trim();

            if (text.Length > maxLen) text = text.Substring(0, maxLen);
            return text;
        }

        private static List<string> ExtractImagesFromScope(string html, int maxImages)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(html)) return results;

            var hardStop = 500;
            var effectiveMax = maxImages <= 0 ? hardStop : Math.Min(maxImages, hardStop);

            foreach (Match m in ImgSrcRegex.Matches(html))
            {
                var url = m.Groups["url"].Value?.Trim();
                url = NewsIngestParser.NormalizeUrl(url);
                if (string.IsNullOrWhiteSpace(url)) continue;
                if (url.Contains("static4style.duoduocdn.com", StringComparison.OrdinalIgnoreCase)) continue;
                if (url.Contains("/logo", StringComparison.OrdinalIgnoreCase)) continue;
                if (url.Contains("policy_icon", StringComparison.OrdinalIgnoreCase)) continue;
                if (url.Contains("/bbsimg.", StringComparison.OrdinalIgnoreCase)) continue;
                if (url.Contains("/wenzitu/", StringComparison.OrdinalIgnoreCase)) continue;
                if (url.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) continue;
                if (results.Contains(url, StringComparer.OrdinalIgnoreCase)) continue;
                results.Add(url);
                if (results.Count >= effectiveMax) break;
            }

            return results;
        }

        private static string UnescapeJsString(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            return input
                .Replace("\\r", "\r")
                .Replace("\\n", "\n")
                .Replace("\\t", "\t")
                .Replace("\\\"", "\"")
                .Replace("\\'", "'")
                .Replace("\\/", "/");
        }

        private static string? PickCoverImage(string existingImageUrl, string html, List<string> images)
        {
            var existing = NewsIngestParser.NormalizeUrl(existingImageUrl);
            if (!string.IsNullOrWhiteSpace(existing)) return existing;

            var tag = OgImageTagRegex.Match(html);
            if (tag.Success)
            {
                var content = ContentAttrRegex.Match(tag.Value);
                if (content.Success)
                {
                    var img = NewsIngestParser.NormalizeUrl(content.Groups["url"].Value);
                    if (!string.IsNullOrWhiteSpace(img)) return img;
                }
            }

            return images.FirstOrDefault();
        }
    }
}
