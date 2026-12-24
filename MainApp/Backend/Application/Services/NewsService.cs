using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Interfaces;
using MainApp.Application.Localization;
using MainApp.Application.Options;
using Microsoft.Extensions.Options;

namespace MainApp.Application.Services
{
    public sealed class NewsService
    {
        private readonly IOptionsSnapshot<NewsOptions> _options;
        private readonly IRedisCacheService _redisCache;
        private readonly INewsArticleRepository _newsRepository;

        public NewsService(
            IOptionsSnapshot<NewsOptions> options,
            IRedisCacheService redisCache,
            INewsArticleRepository newsRepository)
        {
            _options = options;
            _redisCache = redisCache;
            _newsRepository = newsRepository;
        }

        public async Task<NewsResponseDto> GetNewsAsync(string language, string status = "done", int limit = 20, DateTime? before = null, string? tag = null)
        {
            limit = Math.Clamp(limit, 1, 100);
            tag = NormalizeTag(tag);
            status = string.IsNullOrWhiteSpace(status) ? "done" : status.Trim().Trim('`', '"', '\'').ToLowerInvariant();

            var cacheKey = $"news:latest:{status}:{language}:{tag ?? "all"}:{limit}:{before?.ToString("yyyyMMddHHmmss") ?? "latest"}";
            var cachedDto = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cachedDto))
            {
                var deserialized = System.Text.Json.JsonSerializer.Deserialize<NewsResponseDto>(cachedDto);
                if (deserialized != null)
                {
                    return deserialized;
                }
            }

            var items = (tag == null
                ? await _newsRepository.GetLatestByLanguageAndStatusAsync(language, status, limit, before)
                : await _newsRepository.GetLatestByLanguageTagAndStatusAsync(language, tag, status, limit, before)).ToList();
            var nextCursor = items.LastOrDefault()?.PublishedAt;

            var dto = new NewsResponseDto
            {
                Items = items,
                NextCursor = nextCursor,
                GeneratedAtUtc = DateTime.UtcNow
            };

            var serialized = System.Text.Json.JsonSerializer.Serialize(dto);
            await _redisCache.SetStringAsync(cacheKey, serialized, TimeSpan.FromMinutes(2));

            return dto;
        }

        public async Task<IEnumerable<string>> GetTopTagsAsync(string language, int limit)
        {
            limit = Math.Clamp(limit, 1, 50);
            var cacheKey = $"news:tags:done:{language}:{limit}";

            var cached = await _redisCache.GetStringAsync(cacheKey);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var deserialized = System.Text.Json.JsonSerializer.Deserialize<List<string>>(cached);
                if (deserialized != null)
                {
                    return deserialized;
                }
            }

            var exclude = new List<string> { "news" };
            exclude.AddRange(SupportedLanguages.All.Select(x => x.ToLowerInvariant()));
            var tags = (await _newsRepository.GetTopTagsDoneByLanguageAsync(language, limit, exclude)).ToList();

            await _redisCache.SetStringAsync(cacheKey, System.Text.Json.JsonSerializer.Serialize(tags), TimeSpan.FromMinutes(10));
            return tags;
        }

        public async Task<MainApp.Domain.Entities.NewsArticle?> GetByIdAsync(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            var item = await _newsRepository.GetByIdAsync(id);
            if (item == null) return null;
            if (!string.Equals(item.Status, "done", StringComparison.OrdinalIgnoreCase)) return null;
            return item;
        }

        public bool IsEnabled() => _options.Value.FeatureFlags.Enabled;

        private static string? NormalizeTag(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            tag = tag.Trim().Trim('`', '"', '\'');
            return tag.Length == 0 ? null : tag;
        }
    }
}
