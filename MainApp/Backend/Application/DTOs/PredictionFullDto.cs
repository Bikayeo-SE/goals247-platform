using System;
using System.Collections.Generic;
using MainApp.Domain.Entities;

namespace MainApp.Application.DTOs
{
    public sealed class PredictionFullDto
    {
        public int FixtureId { get; set; }
        public MatchPrediction? Predictions { get; set; }
        public PredictionComparisonDto? Comparison { get; set; }
        public PredictionTeamsDto? Teams { get; set; }
        public PredictionLeagueDto? League { get; set; }
        public List<PredictionH2HFixtureDto> H2H { get; set; } = new();
    }

    public sealed class PredictionComparisonDto
    {
        public ComparisonMetricDto? Form { get; set; }
        public ComparisonMetricDto? Att { get; set; }
        public ComparisonMetricDto? Def { get; set; }
        public ComparisonMetricDto? Goals { get; set; }
        public ComparisonMetricDto? H2H { get; set; }
        public ComparisonMetricDto? Total { get; set; }
        public PoissonDistributionDto? PoissonDistribution { get; set; }
    }

    public sealed class ComparisonMetricDto
    {
        public string? Home { get; set; }
        public string? Away { get; set; }
    }

    public sealed class PoissonDistributionDto
    {
        public Dictionary<string, string> Home { get; set; } = new();
        public Dictionary<string, string> Away { get; set; } = new();
    }

    public sealed class PredictionTeamsDto
    {
        public PredictionTeamSnapshotDto? Home { get; set; }
        public PredictionTeamSnapshotDto? Away { get; set; }
    }

    public sealed class PredictionTeamSnapshotDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Logo { get; set; } = string.Empty;
        public PredictionTeamLast5Dto? Last5 { get; set; }
        public string? LeagueForm { get; set; }
    }

    public sealed class PredictionTeamLast5Dto
    {
        public int Played { get; set; }
        public string? Form { get; set; }
        public string? Att { get; set; }
        public string? Def { get; set; }
        public Last5GoalsDto? Goals { get; set; }
    }

    public sealed class Last5GoalsDto
    {
        public Last5GoalsSideDto? For { get; set; }
        public Last5GoalsSideDto? Against { get; set; }
    }

    public sealed class Last5GoalsSideDto
    {
        public int Total { get; set; }
        public string? Average { get; set; }
    }

    public sealed class PredictionLeagueDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Logo { get; set; } = string.Empty;
        public string Country { get; set; } = string.Empty;
        public string Flag { get; set; } = string.Empty;
        public int Season { get; set; }
    }

    public sealed class PredictionH2HFixtureDto
    {
        public int FixtureId { get; set; }
        public DateTime DateUtc { get; set; }
        public string LeagueName { get; set; } = string.Empty;
        public int LeagueId { get; set; }
        public int Season { get; set; }
        public string HomeTeamName { get; set; } = string.Empty;
        public string AwayTeamName { get; set; } = string.Empty;
        public int? HalftimeHome { get; set; }
        public int? HalftimeAway { get; set; }
        public int? FulltimeHome { get; set; }
        public int? FulltimeAway { get; set; }
    }
}

