using System;
using System.Collections.Generic;
using MainApp.Application.Options;
using MainApp.Domain.Entities;

namespace MainApp.Application.DTOs
{
    public class CursorPageDto<T>
    {
        public List<T> Items { get; set; } = new();
        public DateTime? NextCursor { get; set; }
        public DateTime GeneratedAtUtc { get; set; }
    }

    public sealed class WorldCupOverviewDto
    {
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public string Timezone { get; set; } = "UTC";
        public DateTime GeneratedAtUtc { get; set; }

        public WorldCupFeatureFlags FeatureFlags { get; set; } = new();

        public DateTime? FixturesSyncedAtUtc { get; set; }
        public DateTime? StandingsSyncedAtUtc { get; set; }
        public DateTime? PlayersSyncedAtUtc { get; set; }

        public List<FixtureDto> Fixtures { get; set; } = new();
        public Standing? Standings { get; set; }
        public TopScorer? Players { get; set; }
    }

    public sealed class WorldCupBracketDto
    {
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public DateTime GeneratedAtUtc { get; set; }
        public Dictionary<string, List<FixtureDto>> Rounds { get; set; } = new();
    }

    public sealed class WorldCupDigestResponseDto : CursorPageDto<WorldCupDigestItem>
    {
        public int LeagueId { get; set; }
        public int Season { get; set; }
    }

    public sealed class WorldCupNewsResponseDto : CursorPageDto<NewsArticle>
    {
        public int LeagueId { get; set; }
        public int Season { get; set; }
    }
}
