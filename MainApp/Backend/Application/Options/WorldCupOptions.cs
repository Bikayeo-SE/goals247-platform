namespace MainApp.Application.Options
{
    public sealed class WorldCupOptions
    {
        public int LeagueId { get; set; } = 1;
        public int Season { get; set; } = 2026;
        public string Timezone { get; set; } = "UTC";
        public WorldCupFeatureFlags FeatureFlags { get; set; } = new();
        public WorldCupDataPolicy DataPolicy { get; set; } = new();
    }

    public sealed class WorldCupFeatureFlags
    {
        public bool Digest { get; set; } = true;
        public bool EditorialNews { get; set; } = true;
        public bool Bracket { get; set; } = true;
        public bool BestThirdPlaced { get; set; } = true;
    }

    public sealed class WorldCupDataPolicy
    {
        public bool StoreNewsHtml { get; set; } = false;
        public int MaxNewsExcerptLength { get; set; } = 500;
        public int DigestRetentionDays { get; set; } = 120;
    }
}

