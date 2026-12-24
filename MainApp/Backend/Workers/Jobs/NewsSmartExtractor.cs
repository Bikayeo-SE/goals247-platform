using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using MainApp.Domain.Entities;

namespace MainApp.Workers.Jobs
{
    public static class NewsSmartExtractor
    {
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);

        // Common boilerplate phrases/blocks (extend over time from real logs). They match text on Vietnamese news sites.
        private static readonly Regex NoiseTextRegex = new(
            "(^\\s*(Bình luận|Xem tất cả|Đăng xuất|Liên hệ quảng cáo|Tổng biên tập|Phó tổng biên tập|Tổng thư ký|Hotline|Top)\\s*$)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public sealed class ExtractedContent
        {
            public string Text { get; set; } = string.Empty;
            public List<string> Images { get; set; } = new();
            public List<NewsContentBlock> Blocks { get; set; } = new();
        }

        public static ExtractedContent Extract(
            string url,
            string host,
            string html,
            int maxContentLength,
            int maxImages,
            IReadOnlyCollection<string>? allowedVideoHosts = null)
        {
            allowedVideoHosts ??= Array.Empty<string>();

            var parser = new HtmlParser(new HtmlParserOptions
            {
                IsScripting = false
            });
            var doc = parser.ParseDocument(html);

            // Remove global junk
            // NOTE: do not remove iframe/video here, so video blocks can still be extracted.
            RemoveBySelector(doc, "script,style,noscript,svg,form,nav,header,footer,aside");
            RemoveBySelector(doc, "[class*='cookie'],[id*='cookie']");
            RemoveBySelector(doc, "[class*='banner'],[class*='ads'],[id*='ads'],[class*='advert'],[id*='advert']");
            RemoveBySelector(doc, "[class*='share'],[class*='social'],[class*='breadcrumb']");
            RemoveBySelector(doc, "[class*='comment'],[id*='comment']");
            RemoveBySelector(doc, "[class*='related'],[class*='recommend'],[id*='related']");

            // Host profiles: extra selectors for more accurate content
            var profile = GetProfile(host);
            if (profile.RemoveSelectors.Count > 0)
            {
                foreach (var sel in profile.RemoveSelectors)
                {
                    RemoveBySelector(doc, sel);
                }
            }

            var root = SelectRoot(doc, profile.ContentSelectors);
            if (root == null)
            {
                root = doc.QuerySelector("article") ?? doc.QuerySelector("main") ?? doc.Body;
            }
            if (root == null) return new ExtractedContent();

            var blocks = new List<NewsContentBlock>(256);
            var images = new List<string>();
            var textParts = new List<string>();
            var totalText = 0;
            var seenImageUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Query in DOM order
            var nodes = root.QuerySelectorAll("h2,h3,p,figure,img,blockquote,iframe,video");
            foreach (var node in nodes)
            {
                if (blocks.Count > 2000) break;

                var tag = node.TagName.ToLowerInvariant();
                if (tag == "figure")
                {
                    var fig = ExtractFigure(node, url);
                    if (fig != null)
                    {
                        if (!string.IsNullOrWhiteSpace(fig.Url))
                        {
                            // Avoid duplicates: the same image sometimes appears twice in the DOM.
                            if (seenImageUrls.Contains(fig.Url)) continue;
                            seenImageUrls.Add(fig.Url);
                            if (images.Count < maxImages) images.Add(fig.Url);
                        }
                        blocks.Add(fig);
                    }
                    continue;
                }

                if (tag == "img")
                {
                    var imgBlock = ExtractImage(node, url);
                    if (imgBlock != null)
                    {
                        if (!string.IsNullOrWhiteSpace(imgBlock.Url) && !seenImageUrls.Contains(imgBlock.Url))
                        {
                            seenImageUrls.Add(imgBlock.Url);
                            if (images.Count < maxImages) images.Add(imgBlock.Url);
                            blocks.Add(imgBlock);
                        }
                    }
                    continue;
                }

                if (tag == "iframe")
                {
                    var iframeBlock = ExtractIframe(node, url, allowedVideoHosts);
                    if (iframeBlock != null)
                    {
                        blocks.Add(iframeBlock);
                    }
                    continue;
                }

                if (tag == "video")
                {
                    var videoBlock = ExtractVideo(node, url, allowedVideoHosts);
                    if (videoBlock != null)
                    {
                        blocks.Add(videoBlock);
                    }
                    continue;
                }

                if (tag == "p" || tag == "h2" || tag == "h3" || tag == "blockquote")
                {
                    var text = CleanText(node.TextContent);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    if (NoiseTextRegex.IsMatch(text)) continue;
                    if (LooksLikeMenu(text)) continue;

                    // drop very short paragraphs (except captions such as "PHOTO: ...")
                    if (text.Length < profile.MinParagraphLength && !text.StartsWith("ẢNH", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // High link density -> usually a menu/related block
                    var density = ComputeLinkDensity(node);
                    if (density > profile.MaxLinkDensity) continue;

                    var type = tag == "p" ? "p" : (tag == "blockquote" ? "quote" : tag);
                    blocks.Add(new NewsContentBlock { Type = type, Text = text });

                    if (type == "p")
                    {
                        textParts.Add(text);
                        totalText += text.Length;
                        if (totalText >= maxContentLength) break;
                    }
                }
            }

            // Trim theo maxContentLength (defensive)
            var contentText = string.Join("\n\n", textParts);
            if (contentText.Length > maxContentLength)
            {
                contentText = contentText.Substring(0, maxContentLength);
            }

            return new ExtractedContent
            {
                Text = contentText,
                Images = images,
                Blocks = blocks
            };
        }

        private sealed class Profile
        {
            public List<string> ContentSelectors { get; } = new();
            public List<string> RemoveSelectors { get; } = new();
            public int MinParagraphLength { get; set; } = 30;
            public double MaxLinkDensity { get; set; } = 0.35;
        }

        private static Profile GetProfile(string host)
        {
            host = (host ?? string.Empty).Trim().ToLowerInvariant();
            var p = new Profile();

            // Default: avoid removing by "contains header/footer/menu", which can delete the content container
            // on some sites (e.g. voathai). <header>/<footer>/<nav> tags are already removed in the global step.

            if (host.Contains("thanhnien.vn"))
            {
                p.ContentSelectors.Add("article");
                p.ContentSelectors.Add("[class*='detail']");
                p.RemoveSelectors.Add("[class*='comment'],[id*='comment']");
                p.RemoveSelectors.Add("[class*='box'],[class*='related'],[class*='tag']");
                p.MinParagraphLength = 25;
                p.MaxLinkDensity = 0.25;
            }
            else if (host.Contains("vnexpress.net"))
            {
                p.ContentSelectors.Add("article");
                p.ContentSelectors.Add("[class*='sidebar']");
                p.MinParagraphLength = 25;
                p.MaxLinkDensity = 0.3;
            }
            else if (host.Contains("theguardian.com"))
            {
                p.ContentSelectors.Add("article");
                p.MinParagraphLength = 25;
                p.MaxLinkDensity = 0.35;
            }
            else if (host.Contains("bbc.") || host.Contains("bbci.co.uk"))
            {
                p.ContentSelectors.Add("article");
                p.MinParagraphLength = 25;
                p.MaxLinkDensity = 0.35;
            }
            else if (host.Contains("voathai.com") || host.Contains("voanews.com"))
            {
                // voathai: content is usually inside .wsw (rich text)
                p.ContentSelectors.Add(".wsw");
                // remove share/comment/related blocks inside the container
                p.RemoveSelectors.Add(".buttons,.link-content-sharing,.link-comments,.link-print,.section-head,.copyright");
                p.MinParagraphLength = 20;
                p.MaxLinkDensity = 0.45;
            }

            return p;
        }

        private static void RemoveBySelector(IDocument doc, string selector)
        {
            if (doc == null) return;
            if (string.IsNullOrWhiteSpace(selector)) return;
            foreach (var el in doc.QuerySelectorAll(selector).ToArray())
            {
                el.Remove();
            }
        }

        private static IElement? SelectRoot(IDocument doc, IEnumerable<string> selectors)
        {
            var best = (El: (IElement?)null, Score: 0);
            foreach (var sel in selectors ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(sel)) continue;
                foreach (var el in doc.QuerySelectorAll(sel))
                {
                    var score = CleanText(el.TextContent).Length;
                    if (score > best.Score)
                    {
                        best = (el, score);
                    }
                }
            }
            return best.El;
        }

        private static NewsContentBlock? ExtractFigure(IElement figure, string baseUrl)
        {
            var img = figure.QuerySelector("img");
            if (img == null) return null;

            var imgBlock = ExtractImage(img, baseUrl);
            if (imgBlock == null) return null;

            var caption = figure.QuerySelector("figcaption")?.TextContent ?? string.Empty;
            caption = CleanText(caption);
            if (!string.IsNullOrWhiteSpace(caption))
            {
                imgBlock.Caption = caption;
            }
            return imgBlock;
        }

        private static NewsContentBlock? ExtractImage(IElement img, string baseUrl)
        {
            // Avoid duplicates: an img inside a figure is handled by ExtractFigure()
            if (IsInsideFigure(img)) return null;

            var src =
                FirstNonEmpty(
                    img.GetAttribute("src"),
                    img.GetAttribute("data-src"),
                    img.GetAttribute("data-original"),
                    img.GetAttribute("data-lazy-src"),
                    img.GetAttribute("data-img"));

            src = CleanUrl(src);
            if (string.IsNullOrWhiteSpace(src)) return null;

            var abs = MakeAbsolute(baseUrl, src);
            if (string.IsNullOrWhiteSpace(abs)) return null;
            if (IsJunkImageUrl(abs)) return null;
            if (IsInAuthorContext(img)) return null;

            var alt = CleanText(img.GetAttribute("alt") ?? string.Empty);
            return new NewsContentBlock
            {
                Type = "img",
                Url = abs,
                Caption = alt
            };
        }

        private static NewsContentBlock? ExtractIframe(IElement iframe, string baseUrl, IReadOnlyCollection<string> allowedVideoHosts)
        {
            var src =
                FirstNonEmpty(
                    iframe.GetAttribute("src"),
                    iframe.GetAttribute("data-src"),
                    iframe.GetAttribute("data-lazy-src"));

            src = CleanUrl(src);
            if (string.IsNullOrWhiteSpace(src)) return null;

            var abs = MakeAbsolute(baseUrl, src);
            if (string.IsNullOrWhiteSpace(abs)) return null;
            if (!Uri.TryCreate(abs, UriKind.Absolute, out var uri)) return null;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;

            if (!IsAllowedVideoHost(uri.Host, allowedVideoHosts)) return null;

            return new NewsContentBlock
            {
                Type = "iframe",
                Url = abs
            };
        }

        private static NewsContentBlock? ExtractVideo(IElement video, string baseUrl, IReadOnlyCollection<string> allowedVideoHosts)
        {
            var src =
                FirstNonEmpty(
                    video.GetAttribute("src"),
                    video.QuerySelector("source")?.GetAttribute("src"),
                    video.QuerySelector("source")?.GetAttribute("data-src"));

            src = CleanUrl(src);
            if (string.IsNullOrWhiteSpace(src)) return null;

            var abs = MakeAbsolute(baseUrl, src);
            if (string.IsNullOrWhiteSpace(abs)) return null;
            if (!Uri.TryCreate(abs, UriKind.Absolute, out var uri)) return null;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;

            if (!IsAllowedVideoHost(uri.Host, allowedVideoHosts)) return null;

            return new NewsContentBlock
            {
                Type = "video",
                Url = abs
            };
        }

        private static bool IsAllowedVideoHost(string host, IReadOnlyCollection<string> allowedVideoHosts)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            host = host.Trim().ToLowerInvariant();
            foreach (var h in allowedVideoHosts ?? Array.Empty<string>())
            {
                var hh = (h ?? string.Empty).Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(hh)) continue;
                if (host == hh) return true;
                if (hh.StartsWith(".") && host.EndsWith(hh, StringComparison.OrdinalIgnoreCase)) return true;
                if (host.EndsWith("." + hh, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static double ComputeLinkDensity(IElement el)
        {
            var text = CleanText(el.TextContent);
            if (string.IsNullOrWhiteSpace(text)) return 0;

            var linkText = string.Join(" ", el.QuerySelectorAll("a").Select(a => CleanText(a.TextContent)).Where(t => !string.IsNullOrWhiteSpace(t)));
            linkText = CleanText(linkText);
            if (string.IsNullOrWhiteSpace(linkText)) return 0;
            return Math.Clamp((double)linkText.Length / Math.Max(1, text.Length), 0, 1);
        }

        private static bool LooksLikeMenu(string text)
        {
            // Heuristic: menus have many short words/repeated phrases, little punctuation and only categories.
            if (text.Length < 120) return false;

            var punct = text.Count(ch => ch is '.' or ',' or ':' or ';' or '!' or '?');
            if (punct <= 1 && text.Count(ch => ch == ' ') > 20)
            {
                // almost no punctuation but many "words" -> probably a menu
                return true;
            }

            return false;
        }

        private static bool IsJunkImageUrl(string url)
        {
            url = url.ToLowerInvariant();
            if (url.EndsWith(".svg")) return true;
            if (url.Contains("icon_")) return true;
            if (url.Contains("/icon")) return true;
            if (url.Contains("logo")) return true;
            if (url.Contains("policy_icon")) return true;
            if (url.Contains("handle_cert")) return true;

            // thanhnien: author avatars usually look like zoom/80_80/Uploaded/... or contain /authors/
            if (url.Contains("/zoom/80_80/") && url.Contains("/uploaded/")) return true;
            if (url.Contains("/uploaded/authors/")) return true;
            if (url.Contains("/authors/") && url.Contains("uploaded")) return true;
            return false;
        }

        private static bool IsInAuthorContext(IElement el)
        {
            // Drop author avatars / profile images in the byline/author area.
            // Heuristic based on the class/id/anchor href of the nearest ancestors.
            IElement? cur = el;
            for (var i = 0; i < 5 && cur != null; i++)
            {
                var cls = (cur.GetAttribute("class") ?? string.Empty).ToLowerInvariant();
                var id = (cur.GetAttribute("id") ?? string.Empty).ToLowerInvariant();
                if (cls.Contains("author") || cls.Contains("byline") || cls.Contains("avatar") || cls.Contains("profile") ||
                    id.Contains("author") || id.Contains("byline") || id.Contains("avatar") || id.Contains("profile"))
                {
                    return true;
                }

                if (cur.TagName.Equals("A", StringComparison.OrdinalIgnoreCase))
                {
                    var href = (cur.GetAttribute("href") ?? string.Empty).ToLowerInvariant();
                    if (href.Contains("/author/") || href.Contains("author=")) return true;
                }

                cur = cur.ParentElement;
            }

            return false;
        }

        private static bool IsInsideFigure(IElement el)
        {
            IElement? cur = el.ParentElement;
            for (var i = 0; i < 6 && cur != null; i++)
            {
                if (cur.TagName.Equals("FIGURE", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                cur = cur.ParentElement;
            }
            return false;
        }

        private static string CleanText(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            var s = input.Trim();
            s = WhitespaceRegex.Replace(s, " ");
            return s.Trim();
        }

        private static string CleanUrl(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            return input.Trim().Trim('`', '"', '\'');
        }

        private static string? MakeAbsolute(string baseUrl, string url)
        {
            try
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var abs))
                {
                    return abs.ToString();
                }

                if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var b))
                {
                    return url;
                }

                return new Uri(b, url).ToString();
            }
            catch
            {
                return url;
            }
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v!;
            }
            return string.Empty;
        }
    }
}
