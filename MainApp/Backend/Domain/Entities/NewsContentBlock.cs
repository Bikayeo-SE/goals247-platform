using System;

namespace MainApp.Domain.Entities
{
    /// <summary>
    /// Content block, in the order it appears in the article.
    /// Type:
    /// - "p": paragraph
    /// - "img": image
    /// - "h2"/"h3": subheading (depends on the source)
    /// </summary>
    public sealed class NewsContentBlock
    {
        public string Type { get; set; } = "p";

        // Used for Type="p"/"h2"/"h3"/"quote"
        public string Text { get; set; } = string.Empty;

        // Used for Type="img"
        public string Url { get; set; } = string.Empty;

        // Image caption (when it can be extracted)
        public string Caption { get; set; } = string.Empty;
    }
}

