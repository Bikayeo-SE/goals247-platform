using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MainApp.Domain.Entities;
using MainApp.Workers.Options;

namespace MainApp.Workers.Jobs
{
    public static class NewsIngestParser
    {
        private static readonly Regex HtmlTagRegex = new("<.*?>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

        public static List<NewsArticle> ParseFeed(
            string xml,
            RssAllowlistSource source,
            int maxItems,
            int maxExcerptLength,
            string? language = null)
        {
            var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
            var root = doc.Root;
            if (root == null) return new List<NewsArticle>();

            if (root.Name.LocalName.Equals("rss", StringComparison.OrdinalIgnoreCase))
            {
                return ParseRss(doc, source, maxItems, maxExcerptLength, language);
            }

            if (root.Name.LocalName.Equals("feed", StringComparison.OrdinalIgnoreCase))
            {
                return ParseAtom(doc, source, maxItems, maxExcerptLength, language);
            }

            return new List<NewsArticle>();
        }

        private static List<NewsArticle> ParseRss(
            XDocument doc,
            RssAllowlistSource source,
            int maxItems,
            int maxExcerptLength,
            string? language)
        {
            var mediaNs = XNamespace.Get("http://search.yahoo.com/mrss/");
            var contentNs = XNamespace.Get("http://purl.org/rss/1.0/modules/content/");

            var channel = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "channel");
            var items = channel?.Elements().Where(e => e.Name.LocalName == "item") ?? Enumerable.Empty<XElement>();

            var now = DateTime.UtcNow;
            var results = new List<NewsArticle>();

            foreach (var item in items.Take(maxItems))
            {
                var title = NormalizeText(item.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value);
                var link = NormalizeUrl(item.Elements().FirstOrDefault(e => e.Name.LocalName == "link")?.Value);
                var guid = NormalizeText(item.Elements().FirstOrDefault(e => e.Name.LocalName == "guid")?.Value);
                var description = item.Elements().FirstOrDefault(e => e.Name.LocalName == "description")?.Value;
                var contentEncoded = item.Element(contentNs + "encoded")?.Value;

                var excerptRaw = contentEncoded ?? description ?? string.Empty;
                var excerpt = Truncate(NormalizeText(StripHtml(excerptRaw)), maxExcerptLength);

                var pubDateStr = item.Elements().FirstOrDefault(e => e.Name.LocalName == "pubDate")?.Value;
                var publishedAt = ParseDateTimeUtc(pubDateStr) ?? now;

                var enclosureUrl = item.Elements()
                    .Where(e => e.Name.LocalName == "enclosure")
                    .Select(e => e.Attribute("url")?.Value)
                    .Select(NormalizeUrl)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                var mediaUrl = item.Elements()
                    .Where(e => e.Name == mediaNs + "content" || e.Name == mediaNs + "thumbnail")
                    .Select(e => e.Attribute("url")?.Value)
                    .Select(NormalizeUrl)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                var imageUrl = mediaUrl ?? enclosureUrl ?? string.Empty;

                var tags = new List<string>();
                tags.AddRange(item.Elements().Where(e => e.Name.LocalName == "category").Select(e => e.Value));
                tags = NormalizeTags(tags);

                var stableKey = FirstNonEmpty(link, guid, title);
                if (string.IsNullOrWhiteSpace(stableKey)) continue;
                if (!string.IsNullOrWhiteSpace(language))
                {
                    stableKey = $"{language}|{stableKey}";
                }

                results.Add(new NewsArticle
                {
                    Id = ComputeId(source.SourceName, stableKey),
                    Language = language ?? string.Empty,
                    SourceName = source.SourceName,
                    SourceUrl = source.SourceUrl ?? string.Empty,
                    Url = link ?? string.Empty,
                    UrlNormalized = link ?? string.Empty,
                    Title = title ?? string.Empty,
                    Excerpt = excerpt,
                    ImageUrl = imageUrl,
                    Status = "new",
                    ContentText = string.Empty,
                    ContentImages = new List<string>(),
                    DetailAttemptCount = 0,
                    DetailFetchedAt = null,
                    PublishedAt = publishedAt,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Tags = tags
                });
            }

            return results;
        }

        private static List<NewsArticle> ParseAtom(
            XDocument doc,
            RssAllowlistSource source,
            int maxItems,
            int maxExcerptLength,
            string? language)
        {
            var mediaNs = XNamespace.Get("http://search.yahoo.com/mrss/");

            var entries = doc.Root?.Elements().Where(e => e.Name.LocalName == "entry") ?? Enumerable.Empty<XElement>();

            var now = DateTime.UtcNow;
            var results = new List<NewsArticle>();

            foreach (var entry in entries.Take(maxItems))
            {
                var title = NormalizeText(entry.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value);
                var atomId = NormalizeText(entry.Elements().FirstOrDefault(e => e.Name.LocalName == "id")?.Value);

                var link = entry.Elements()
                    .Where(e => e.Name.LocalName == "link")
                    .Select(e => new
                    {
                        Rel = e.Attribute("rel")?.Value,
                        Href = e.Attribute("href")?.Value
                    })
                    .Where(x => string.IsNullOrWhiteSpace(x.Rel) || x.Rel == "alternate")
                    .Select(x => NormalizeUrl(x.Href))
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                var summary = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "summary")?.Value;
                var content = entry.Elements().FirstOrDefault(e => e.Name.LocalName == "content")?.Value;
                var excerptRaw = content ?? summary ?? string.Empty;
                var excerpt = Truncate(NormalizeText(StripHtml(excerptRaw)), maxExcerptLength);

                var dateStr =
                    entry.Elements().FirstOrDefault(e => e.Name.LocalName == "published")?.Value ??
                    entry.Elements().FirstOrDefault(e => e.Name.LocalName == "updated")?.Value;
                var publishedAt = ParseDateTimeUtc(dateStr) ?? now;

                var mediaUrl = entry.Elements()
                    .Where(e => e.Name == mediaNs + "content" || e.Name == mediaNs + "thumbnail")
                    .Select(e => e.Attribute("url")?.Value)
                    .Select(NormalizeUrl)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                var enclosureUrl = entry.Elements()
                    .Where(e => e.Name.LocalName == "link")
                    .Where(e => e.Attribute("rel")?.Value == "enclosure")
                    .Select(e => e.Attribute("href")?.Value)
                    .Select(NormalizeUrl)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                var imageUrl = mediaUrl ?? enclosureUrl ?? string.Empty;

                var tags = new List<string>();
                tags.AddRange(entry.Elements()
                    .Where(e => e.Name.LocalName == "category")
                    .Select(e => e.Attribute("term")?.Value ?? e.Value));
                tags = NormalizeTags(tags);

                var stableKey = FirstNonEmpty(link, atomId, title);
                if (string.IsNullOrWhiteSpace(stableKey)) continue;
                if (!string.IsNullOrWhiteSpace(language))
                {
                    stableKey = $"{language}|{stableKey}";
                }

                results.Add(new NewsArticle
                {
                    Id = ComputeId(source.SourceName, stableKey),
                    Language = language ?? string.Empty,
                    SourceName = source.SourceName,
                    SourceUrl = source.SourceUrl ?? string.Empty,
                    Url = link ?? string.Empty,
                    UrlNormalized = link ?? string.Empty,
                    Title = title ?? string.Empty,
                    Excerpt = excerpt,
                    ImageUrl = imageUrl,
                    Status = "new",
                    ContentText = string.Empty,
                    ContentImages = new List<string>(),
                    DetailAttemptCount = 0,
                    DetailFetchedAt = null,
                    PublishedAt = publishedAt,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Tags = tags
                });
            }

            return results;
        }

        internal static string ComputeId(string sourceName, string stableKey)
        {
            var input = $"{sourceName}|{stableKey}";
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        public static string? NormalizeUrl(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim().Trim('`', '"', '\'');
            if (input.StartsWith("//", StringComparison.Ordinal))
            {
                input = "https:" + input;
            }

            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri)) return input;

            var builder = new UriBuilder(uri) { Fragment = string.Empty };
            if (!string.IsNullOrWhiteSpace(builder.Query))
            {
                var kept = new List<(string Key, string Value)>();
                var query = builder.Query.TrimStart('?');
                foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var idx = part.IndexOf('=');
                    var key = idx >= 0 ? part.Substring(0, idx) : part;
                    var value = idx >= 0 ? part.Substring(idx + 1) : string.Empty;
                    key = Uri.UnescapeDataString(key);

                    if (key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("fbclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("gclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("yclid", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key.Equals("ref", StringComparison.OrdinalIgnoreCase)) continue;

                    kept.Add((key, Uri.UnescapeDataString(value)));
                }

                if (kept.Count == 0)
                {
                    builder.Query = string.Empty;
                }
                else
                {
                    builder.Query = string.Join("&", kept.Select(kv =>
                        $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
                }
            }

            return builder.Uri.ToString();
        }

        private static string StripHtml(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            var withoutTags = HtmlTagRegex.Replace(input, " ");
            return System.Net.WebUtility.HtmlDecode(withoutTags);
        }

        private static string? NormalizeText(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            var decoded = System.Net.WebUtility.HtmlDecode(input);
            decoded = HtmlTagRegex.Replace(decoded, " ");
            decoded = WhitespaceRegex.Replace(decoded, " ").Trim();
            return decoded.Length == 0 ? null : decoded;
        }

        private static List<string> NormalizeTags(List<string> tags)
        {
            return tags
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Select(x => x.Length > 32 ? x.Substring(0, 32) : x)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string Truncate(string? input, int max)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            if (max <= 0) return string.Empty;
            return input.Length <= max ? input : input.Substring(0, max);
        }

        private static DateTime? ParseDateTimeUtc(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            if (DateTimeOffset.TryParse(input, out var dto))
            {
                return dto.UtcDateTime;
            }
            return null;
        }

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v;
            }
            return null;
        }
    }
}
