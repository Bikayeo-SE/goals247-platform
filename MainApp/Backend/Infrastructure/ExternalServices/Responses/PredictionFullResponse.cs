using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public sealed class PredictionFullResponse
    {
        [JsonPropertyName("predictions")]
        public PredictionDetailInfo Predictions { get; set; } = new();

        [JsonPropertyName("comparison")]
        public PredictionComparisonInfo Comparison { get; set; } = new();

        [JsonPropertyName("teams")]
        public PredictionTeamsInfo Teams { get; set; } = new();

        [JsonPropertyName("league")]
        public PredictionLeagueInfo League { get; set; } = new();

        [JsonPropertyName("h2h")]
        public List<PredictionH2HFixtureInfo> H2H { get; set; } = new();
    }

    public sealed class PredictionComparisonInfo
    {
        [JsonPropertyName("form")]
        public ComparisonMetricInfo Form { get; set; } = new();

        [JsonPropertyName("att")]
        public ComparisonMetricInfo Att { get; set; } = new();

        [JsonPropertyName("def")]
        public ComparisonMetricInfo Def { get; set; } = new();

        [JsonPropertyName("goals")]
        public ComparisonMetricInfo Goals { get; set; } = new();

        [JsonPropertyName("h2h")]
        public ComparisonMetricInfo H2H { get; set; } = new();

        [JsonPropertyName("total")]
        public ComparisonMetricInfo Total { get; set; } = new();

        [JsonPropertyName("poisson_distribution")]
        public PoissonDistributionInfo PoissonDistribution { get; set; } = new();
    }

    public sealed class ComparisonMetricInfo
    {
        [JsonPropertyName("home")]
        public string Home { get; set; } = string.Empty;

        [JsonPropertyName("away")]
        public string Away { get; set; } = string.Empty;
    }

    public sealed class PoissonDistributionInfo
    {
        [JsonPropertyName("home")]
        public JsonElement Home { get; set; }

        [JsonPropertyName("away")]
        public JsonElement Away { get; set; }
    }

    public sealed class PredictionTeamsInfo
    {
        [JsonPropertyName("home")]
        public PredictionTeamInfo Home { get; set; } = new();

        [JsonPropertyName("away")]
        public PredictionTeamInfo Away { get; set; } = new();
    }

    public sealed class PredictionTeamInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;

        [JsonPropertyName("last_5")]
        public PredictionTeamLast5Info Last5 { get; set; } = new();

        [JsonPropertyName("league")]
        public PredictionTeamLeagueInfo League { get; set; } = new();
    }

    public sealed class PredictionTeamLast5Info
    {
        [JsonPropertyName("played")]
        public int Played { get; set; }

        [JsonPropertyName("form")]
        public string Form { get; set; } = string.Empty;

        [JsonPropertyName("att")]
        public string Att { get; set; } = string.Empty;

        [JsonPropertyName("def")]
        public string Def { get; set; } = string.Empty;

        [JsonPropertyName("goals")]
        public PredictionTeamLast5GoalsInfo Goals { get; set; } = new();
    }

    public sealed class PredictionTeamLast5GoalsInfo
    {
        [JsonPropertyName("for")]
        public PredictionTeamLast5GoalsSideInfo For { get; set; } = new();

        [JsonPropertyName("against")]
        public PredictionTeamLast5GoalsSideInfo Against { get; set; } = new();
    }

    public sealed class PredictionTeamLast5GoalsSideInfo
    {
        [JsonPropertyName("total")]
        public int Total { get; set; }

        [JsonPropertyName("average")]
        public string Average { get; set; } = string.Empty;
    }

    public sealed class PredictionTeamLeagueInfo
    {
        [JsonPropertyName("form")]
        public string Form { get; set; } = string.Empty;
    }

    public sealed class PredictionLeagueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;

        [JsonPropertyName("country")]
        public string Country { get; set; } = string.Empty;

        [JsonPropertyName("flag")]
        public string Flag { get; set; } = string.Empty;

        [JsonPropertyName("season")]
        public int Season { get; set; }
    }

    public sealed class PredictionH2HFixtureInfo
    {
        [JsonPropertyName("fixture")]
        public PredictionH2HFixtureMetaInfo Fixture { get; set; } = new();

        [JsonPropertyName("league")]
        public PredictionH2HLeagueInfo League { get; set; } = new();

        [JsonPropertyName("teams")]
        public PredictionH2HTeamsInfo Teams { get; set; } = new();

        [JsonPropertyName("score")]
        public PredictionH2HScoreInfo Score { get; set; } = new();
    }

    public sealed class PredictionH2HFixtureMetaInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("date")]
        public DateTime Date { get; set; }
    }

    public sealed class PredictionH2HLeagueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("season")]
        public int Season { get; set; }
    }

    public sealed class PredictionH2HTeamsInfo
    {
        [JsonPropertyName("home")]
        public PredictionH2HTeamInfo Home { get; set; } = new();

        [JsonPropertyName("away")]
        public PredictionH2HTeamInfo Away { get; set; } = new();
    }

    public sealed class PredictionH2HTeamInfo
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public sealed class PredictionH2HScoreInfo
    {
        [JsonPropertyName("halftime")]
        public PredictionH2HScoreSideInfo Halftime { get; set; } = new();

        [JsonPropertyName("fulltime")]
        public PredictionH2HScoreSideInfo Fulltime { get; set; } = new();
    }

    public sealed class PredictionH2HScoreSideInfo
    {
        [JsonPropertyName("home")]
        public int? Home { get; set; }

        [JsonPropertyName("away")]
        public int? Away { get; set; }
    }
}
