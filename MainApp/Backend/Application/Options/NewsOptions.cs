namespace MainApp.Application.Options
{
    public sealed class NewsOptions
    {
        public NewsFeatureFlags FeatureFlags { get; set; } = new();
        public NewsDataPolicy DataPolicy { get; set; } = new();

        /// <summary>
        /// Whitelist host cho video embed (iframe/video) khi crawl news detail.
        /// Examples: youtube.com, youtube-nocookie.com, player.vimeo.com, www.facebook.com, thanhnien.vn...
        /// </summary>
        public string[] AllowedVideoHosts { get; set; } = System.Array.Empty<string>();
    }

    public sealed class NewsFeatureFlags
    {
        public bool Enabled { get; set; } = true;
    }

    public sealed class NewsDataPolicy
    {
        public int MaxNewsExcerptLength { get; set; } = 500;
    }
}

