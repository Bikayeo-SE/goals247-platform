using System;
using System.Collections.Generic;

namespace MainApp.Application.DTOs
{
    public sealed class OracleNext24hDto
    {
        public DateTime GeneratedAtUtc { get; set; }
        public DateTime WindowStartUtc { get; set; }
        public DateTime WindowEndUtc { get; set; }
        public DateTime? RefreshedAtUtc { get; set; }
        public List<OraclePredictionItemDto> Items { get; set; } = new();
    }

    public sealed class OraclePredictionItemDto
    {
        public int FixtureId { get; set; }
        public DateTime KickoffUtc { get; set; }

        public int LeagueId { get; set; }
        public string LeagueName { get; set; } = string.Empty;
        public string LeagueLogo { get; set; } = string.Empty;
        public int Season { get; set; }
        public string Round { get; set; } = string.Empty;

        public int HomeTeamId { get; set; }
        public string HomeTeamName { get; set; } = string.Empty;
        public string HomeTeamLogo { get; set; } = string.Empty;

        public int AwayTeamId { get; set; }
        public string AwayTeamName { get; set; } = string.Empty;
        public string AwayTeamLogo { get; set; } = string.Empty;

        public string PredictedWinner { get; set; } = string.Empty;
        public bool? WinOrDraw { get; set; }

        public int? PredictedFullTimeHome { get; set; }
        public int? PredictedFullTimeAway { get; set; }

        public string? Advice { get; set; }
        public OraclePredictionPercentDto? Percent { get; set; }

        public OracleConsensusDto? Consensus { get; set; }
        public OracleScorelineDto? PredictedFtScore { get; set; }
    }

    public sealed class OraclePredictionPercentDto
    {
        public string? Home { get; set; }
        public string? Draw { get; set; }
        public string? Away { get; set; }
    }

    public sealed class OracleConsensusDto
    {
        public double Home { get; set; }
        public double Draw { get; set; }
        public double Away { get; set; }
        public double ConfidenceScore { get; set; }
        public string ConfidenceLabel { get; set; } = "Low";
        public List<string> Sources { get; set; } = new();
    }

    public sealed class OracleScorelineDto
    {
        public int Home { get; set; }
        public int Away { get; set; }
        public double Probability { get; set; }
        public string Source { get; set; } = "unknown";
    }

    public sealed class OracleScorePredictionsDto
    {
        public List<OracleScorelineDto> FullTime { get; set; } = new();
        public List<OracleScorelineDto> HalfTime { get; set; } = new();
        public List<OracleScorelineDto> SecondHalf { get; set; } = new();
    }

    public sealed class OracleOddsExcerptDto
    {
        public int BookmakersCount { get; set; }
        public string? Update { get; set; }
        public List<string> MarketsUsed { get; set; } = new();
        public List<string> MarketsAvailable { get; set; } = new();
    }

    public sealed class OracleFixtureDetailDto
    {
        public DateTime GeneratedAtUtc { get; set; }
        public DateTime? RefreshedAtUtc { get; set; }
        public OraclePredictionItemDto Overview { get; set; } = new();
        public OracleConsensusDto Consensus { get; set; } = new();
        public OracleScorePredictionsDto Scores { get; set; } = new();
        public PredictionFullDto? PredictionFull { get; set; }
        public OracleOddsExcerptDto? Odds { get; set; }
    }
}
