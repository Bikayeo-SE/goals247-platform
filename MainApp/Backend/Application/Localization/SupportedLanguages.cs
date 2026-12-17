using System;
using System.Collections.Generic;

namespace MainApp.Application.Localization
{
    public static class SupportedLanguages
    {
        public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
        {
            "en",
            "vi",
            "zh",
            "th"
        };

        /// <summary>
        /// Normalises a language to lowercase ISO-639-1.
        /// Accepts locale-style input: en-US, vi-VN, zh-CN, th-TH...
        /// </summary>
        public static string? Normalize(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;

            input = input.Trim();
            var sepIdx = input.IndexOfAny(new[] { '-', '_' });
            if (sepIdx > 0)
            {
                input = input.Substring(0, sepIdx);
            }

            input = input.Trim().ToLowerInvariant();
            return All.Contains(input) ? input : null;
        }
    }
}

