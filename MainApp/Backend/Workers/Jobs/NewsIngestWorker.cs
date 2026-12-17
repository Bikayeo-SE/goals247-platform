using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Options;
using MainApp.Workers.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Workers.Jobs
{
    public sealed class NewsIngestWorker : BackgroundService
    {
        private static readonly Meter Meter = new("MainApp.Workers.NewsIngest", "1.0.0");
        private static readonly Counter<long> FeedFetchSuccessTotal = Meter.CreateCounter<long>("news_rss_feed_fetch_success_total");
        private static readonly Counter<long> FeedFetchFailureTotal = Meter.CreateCounter<long>("news_rss_feed_fetch_failure_total");
        private static readonly Counter<long> FeedItemsParsedTotal = Meter.CreateCounter<long>("news_rss_items_parsed_total");
        private static readonly Counter<long> ArticlesUpsertedTotal = Meter.CreateCounter<long>("news_rss_articles_upserted_total");
        private static readonly Counter<long> ArticlesDedupedTotal = Meter.CreateCounter<long>("news_rss_articles_deduped_total");
        private static readonly Counter<long> ArticlesFilteredTotal = Meter.CreateCounter<long>("news_rss_articles_filtered_total");
        private static readonly Histogram<double> FeedFetchDurationMs = Meter.CreateHistogram<double>("news_rss_feed_fetch_duration_ms");

        private static readonly Random Jitter = new();
        private static readonly Regex CjkRegex = new(@"[\u4E00-\u9FFF]", RegexOptions.Compiled);
        private static readonly Regex OgImageTagRegex = new("<meta[^>]+(?:property|name)=[\"'](?:og:image|twitter:image)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex ContentAttrRegex = new("content=[\"'](?<url>[^\"']+)[\"']", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex ImgSrcRegex = new("<img[^>]+src=[\"'](?<url>[^\"']+)[\"'][^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private const int MaxImageFetchPerRun = 12;

        private readonly ILogger<NewsIngestWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly NewsIngestWorkerOptions _options;
        private readonly NewsOptions _newsOptions;

        public NewsIngestWorker(
            ILogger<NewsIngestWorker> logger,
            IServiceProvider serviceProvider,
            IHttpClientFactory httpClientFactory,
            IOptions<NewsIngestWorkerOptions> options,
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
            _logger.LogInformation("NewsIngestWorker is starting.");

            if (!_newsOptions.FeatureFlags.Enabled)
            {
                _logger.LogInformation("NewsIngestWorker is disabled because News.FeatureFlags.Enabled=false.");
                return;
            }

            if (!_options.Enabled)
            {
                _logger.LogInformation("NewsIngestWorker is disabled in configuration.");
                return;
            }

            if (_options.StartupDelay > TimeSpan.Zero)
            {
                _logger.LogInformation("NewsIngestWorker waiting for {Delay} before starting.", _options.StartupDelay);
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
                    _logger.LogError(ex, "NewsIngestWorker run failed.");
                    using var scope = _serviceProvider.CreateScope();
                    var errRepo = scope.ServiceProvider.GetRequiredService<IWorkerErrorLogRepository>();
                    _ = WorkerErrorLogger.LogAsync(errRepo, _logger, "NewsIngestWorker", "OuterLoop", ex);
                }

                await Task.Delay(_options.Interval, stoppingToken);
            }
        }

        private async Task RunOnceAsync(CancellationToken stoppingToken)
        {
            var allowlist = _options.Allowlist
                .Where(x => x.Enabled)
                .Where(x => !string.IsNullOrWhiteSpace(x.SourceName))
                .Where(x => !string.IsNullOrWhiteSpace(x.FeedUrl) || !string.IsNullOrWhiteSpace(x.FeedUrlTemplate))
                .ToList();

            if (allowlist.Count == 0)
            {
                _logger.LogInformation("NewsIngestWorker skipped: allowlist is empty.");
                return;
            }

            _logger.LogInformation("NewsIngestWorker ingesting from {Count} allowlisted RSS sources.", allowlist.Count);

            using var scope = _serviceProvider.CreateScope();
            var newsRepo = scope.ServiceProvider.GetRequiredService<INewsArticleRepository>();

            foreach (var source in allowlist)
            {
                if (stoppingToken.IsCancellationRequested) break;

                try
                {
                    var (includeRegex, includeInvalid) = TryBuildRegex(source.IncludeRegex);
                    var (excludeRegex, excludeInvalid) = TryBuildRegex(source.ExcludeRegex);
                    if (includeInvalid || excludeInvalid)
                    {
                        _logger.LogWarning("NewsIngestWorker skipped source={Source} due to invalid regex config.", source.SourceName);
                        continue;
                    }

                    var languages = ResolveSourceLanguages(source);
                    foreach (var language in languages)
                    {
                        if (stoppingToken.IsCancellationRequested) break;

                        var feedUrl = BuildFeedUrl(source, language);
                        if (string.IsNullOrWhiteSpace(feedUrl)) continue;

                        var host = GetHostOrUnknown(feedUrl);
                        var sourceLabel = $"{source.SourceName}:{language}";

                        var sw = Stopwatch.StartNew();
                        var xml = await FetchStringWithRetryAsync(feedUrl, stoppingToken);
                        sw.Stop();

                        FeedFetchDurationMs.Record(sw.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("source", sourceLabel));
                        FeedFetchSuccessTotal.Add(1, new KeyValuePair<string, object?>("source", sourceLabel));

                        var items = NewsIngestParser.ParseFeed(
                            xml,
                            source,
                            _options.MaxItemsPerFeed,
                            _newsOptions.DataPolicy.MaxNewsExcerptLength,
                            language);
                        FeedItemsParsedTotal.Add(items.Count, new KeyValuePair<string, object?>("source", sourceLabel));

                        var seenIds = new HashSet<string>(StringComparer.Ordinal);
                        var imageFetched = 0;
                        var upserted = 0;
                        var deduped = 0;
                        var filtered = 0;

                        foreach (var item in items)
                        {
                            if (!ShouldIngest(item, source, includeRegex, excludeRegex))
                            {
                                filtered++;
                                continue;
                            }

                            if (!seenIds.Add(item.Id))
                            {
                                deduped++;
                                continue;
                            }

                            if (!string.IsNullOrWhiteSpace(source.IncludeRegex) &&
                                !item.Tags.Contains("worldcup", StringComparer.OrdinalIgnoreCase))
                            {
                                item.Tags.Add("worldcup");
                            }

                            if (string.IsNullOrWhiteSpace(item.ImageUrl) && imageFetched < MaxImageFetchPerRun)
                            {
                                var image = await TryFetchOgImageAsync(item.Url, stoppingToken);
                                if (!string.IsNullOrWhiteSpace(image))
                                {
                                    item.ImageUrl = image!;
                                }
                                imageFetched++;
                            }

                            // Ensure language is always set (defensive).
                            item.Language = language;

                            await newsRepo.UpsertOverviewAsync(item);
                            upserted++;
                        }

                        ArticlesUpsertedTotal.Add(upserted, new KeyValuePair<string, object?>("source", sourceLabel));
                        ArticlesDedupedTotal.Add(deduped, new KeyValuePair<string, object?>("source", sourceLabel));
                        ArticlesFilteredTotal.Add(filtered, new KeyValuePair<string, object?>("source", sourceLabel));

                        _logger.LogInformation(
                            "NewsIngestWorker source={Source} host={Host} language={Language} parsed={Parsed} filtered={Filtered} upserted={Upserted} deduped={Deduped}.",
                            source.SourceName,
                            host,
                            language,
                            items.Count,
                            filtered,
                            upserted,
                            deduped);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    FeedFetchFailureTotal.Add(1, new KeyValuePair<string, object?>("source", source.SourceName));
                    _logger.LogWarning(ex, "NewsIngestWorker failed for source={Source}.", source.SourceName);
                }
            }
        }

        private async Task<string> FetchStringWithRetryAsync(string feedUrl, CancellationToken stoppingToken)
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
                    using var req = new HttpRequestMessage(HttpMethod.Get, feedUrl);
                    req.Headers.TryAddWithoutValidation("User-Agent", "MainApp-NewsIngest/1.0");
                    req.Headers.TryAddWithoutValidation("Accept", "application/rss+xml, application/atom+xml, application/xml, text/xml;q=0.9, */*;q=0.8");

                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                    resp.EnsureSuccessStatusCode();

                    await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                    using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                    return await reader.ReadToEndAsync(cts.Token);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
                {
                    last = ex;
                    if (attempt > _options.MaxRetries) break;
                    var delay = ComputeRetryDelay(attempt, _options.RetryBaseDelay);
                    await Task.Delay(delay, stoppingToken);
                }
            }

            throw new InvalidOperationException($"RSS fetch failed after {attempt} attempts.", last);
        }

        private async Task<string?> TryFetchOgImageAsync(string url, CancellationToken stoppingToken)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = NewsIngestParser.NormalizeUrl(url) ?? url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out _)) return null;

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                cts.CancelAfter(_options.RequestTimeout);

                var client = _httpClientFactory.CreateClient();
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "MainApp-NewsIngest/1.0");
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
                        var img = content.Groups["url"].Value?.Trim();
                        var normalized = NewsIngestParser.NormalizeUrl(img);
                        if (!string.IsNullOrWhiteSpace(normalized)) return normalized;
                    }
                }

                foreach (Match m in ImgSrcRegex.Matches(html))
                {
                    var img = m.Groups["url"].Value?.Trim();
                    var normalized = NewsIngestParser.NormalizeUrl(img);
                    if (string.IsNullOrWhiteSpace(normalized)) continue;
                    if (normalized.Contains("static4style.duoduocdn.com", StringComparison.OrdinalIgnoreCase)) continue;
                    if (normalized.Contains("/logo", StringComparison.OrdinalIgnoreCase)) continue;
                    if (normalized.Contains("policy_icon", StringComparison.OrdinalIgnoreCase)) continue;
                    if (normalized.Contains("/bbsimg.", StringComparison.OrdinalIgnoreCase)) continue;

                    return normalized;
                }

                return null;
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

        private IEnumerable<string> ResolveSourceLanguages(RssAllowlistSource source)
        {
            // 1) If the source is pinned to one language -> only ingest that language.
            var pinned = NormalizeLanguageCode(source.Language);
            if (!string.IsNullOrWhiteSpace(pinned))
            {
                return new[] { pinned! };
            }

            // 2) If there is a template -> loop over options.Languages
            if (!string.IsNullOrWhiteSpace(source.FeedUrlTemplate))
            {
                var list = _options.Languages
                    .Select(NormalizeLanguageCode)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                return list.Count > 0 ? list : new[] { "zh" };
            }

            // 3) Legacy: ingest once and treat it as zh (CN-only).
            return new[] { "zh" };
        }

        private static string BuildFeedUrl(RssAllowlistSource source, string language)
        {
            if (!string.IsNullOrWhiteSpace(source.FeedUrlTemplate))
            {
                return source.FeedUrlTemplate.Replace("{lang}", language, StringComparison.OrdinalIgnoreCase);
            }

            return source.FeedUrl;
        }

        private static string? NormalizeLanguageCode(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();

            var sepIdx = input.IndexOfAny(new[] { '-', '_' });
            if (sepIdx > 0)
            {
                input = input.Substring(0, sepIdx);
            }

            input = input.Trim().ToLowerInvariant();
            return input.Length == 0 ? null : input;
        }

        private static string GetHostOrUnknown(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return uri.Host;
            }
            return "unknown";
        }

        private static (Regex? Regex, bool Invalid) TryBuildRegex(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return (null, false);
            try
            {
                return (new Regex(input, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), false);
            }
            catch
            {
                return (null, true);
            }
        }

        private static bool ShouldIngest(
            MainApp.Domain.Entities.NewsArticle item,
            RssAllowlistSource source,
            Regex? includeRegex,
            Regex? excludeRegex)
        {
            var text = string.Join(
                "\n",
                item.Title ?? string.Empty,
                item.Excerpt ?? string.Empty,
                item.Url ?? string.Empty,
                string.Join(",", item.Tags ?? new List<string>()));

            if (source.RequireChinese)
            {
                if (!CjkRegex.IsMatch(text))
                {
                    return false;
                }
            }

            if (includeRegex != null && !includeRegex.IsMatch(text))
            {
                return false;
            }

            if (excludeRegex != null && excludeRegex.IsMatch(text))
            {
                return false;
            }

            return true;
        }
    }
}
