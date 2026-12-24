using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class MatchDetailsResponse
    {
        [JsonPropertyName("fixture")]
        public FixtureInfo Fixture { get; set; } = new();

        [JsonPropertyName("events")]
        public List<EventInfo> Events { get; set; } = new();

        [JsonPropertyName("lineups")]
        public List<LineupInfo> Lineups { get; set; } = new();

        [JsonPropertyName("statistics")]
        public List<StatisticsInfo> Statistics { get; set; } = new();

        [JsonPropertyName("score")]
        public ScoreInfo? Score { get; set; }
    }

    public class ScoreInfo
    {
        [JsonPropertyName("halftime")]
        public TeamScoreInfo? Halftime { get; set; }

        [JsonPropertyName("fulltime")]
        public TeamScoreInfo? Fulltime { get; set; }

        [JsonPropertyName("extratime")]
        public TeamScoreInfo? Extratime { get; set; }

        [JsonPropertyName("penalty")]
        public TeamScoreInfo? Penalty { get; set; }
    }

    public class TeamScoreInfo
    {
        [JsonPropertyName("home")]
        public int? Home { get; set; }

        [JsonPropertyName("away")]
        public int? Away { get; set; }
    }

    public class EventInfo
    {
        [JsonPropertyName("time")]
        public TimeInfo Time { get; set; } = new();

        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("player")]
        public EventPlayerInfo Player { get; set; } = new();

        [JsonPropertyName("assist")]
        public EventPlayerInfo Assist { get; set; } = new();

        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("detail")]
        public string Detail { get; set; } = string.Empty;

        [JsonPropertyName("comments")]
        public string Comments { get; set; } = string.Empty;
    }

    public class TimeInfo
    {
        [JsonPropertyName("elapsed")]
        public int Elapsed { get; set; }

        [JsonPropertyName("extra")]
        public int? Extra { get; set; }
    }

    public class EventTeamInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public class EventPlayerInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public class LineupInfo
    {
        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("formation")]
        public string Formation { get; set; } = string.Empty;

        [JsonPropertyName("startXI")]
        public List<PlayerWrapper> StartXI { get; set; } = new();

        [JsonPropertyName("substitutes")]
        public List<PlayerWrapper> Substitutes { get; set; } = new();

        [JsonPropertyName("coach")]
        public CoachInfo? Coach { get; set; }
    }

    public class PlayerWrapper
    {
        [JsonPropertyName("player")]
        public LineupPlayerInfo Player { get; set; } = new();
    }

    public class LineupPlayerInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("number")]
        public int? Number { get; set; }

        [JsonPropertyName("pos")]
        public string Position { get; set; } = string.Empty;
    }

    public class CoachInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public class StatisticsInfo
    {
        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("statistics")]
        public List<StatItem> Statistics { get; set; } = new();
    }

    public class StatItem
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("value")]
        public object? Value { get; set; }
    }
}
