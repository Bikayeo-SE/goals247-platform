using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class StandingResponse
    {
        [JsonPropertyName("league")]
        public StandingLeagueInfo League { get; set; } = new();
    }

    public class StandingLeagueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("season")]
        public int? Season { get; set; }

        [JsonPropertyName("standings")]
        public List<List<StandingTeamInfo>> Standings { get; set; } = new();
    }

    public class StandingTeamInfo
    {
        [JsonPropertyName("rank")]
        public int? Rank { get; set; }

        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("points")]
        public int? Points { get; set; }

        [JsonPropertyName("goalsDiff")]
        public int? GoalsDiff { get; set; }

        [JsonPropertyName("group")]
        public string Group { get; set; } = string.Empty;

        [JsonPropertyName("form")]
        public string Form { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("all")]
        public StandingRecordInfo All { get; set; } = new();

        [JsonPropertyName("home")]
        public StandingRecordInfo Home { get; set; } = new();

        [JsonPropertyName("away")]
        public StandingRecordInfo Away { get; set; } = new();

        [JsonPropertyName("update")]
        public string Update { get; set; } = string.Empty;
    }

    public class StandingRecordInfo
    {
        [JsonPropertyName("played")]
        public int? Played { get; set; }

        [JsonPropertyName("win")]
        public int? Win { get; set; }

        [JsonPropertyName("draw")]
        public int? Draw { get; set; }

        [JsonPropertyName("lose")]
        public int? Lose { get; set; }

        [JsonPropertyName("goals")]
        public StandingGoalsInfo Goals { get; set; } = new();
    }

    public class StandingGoalsInfo
    {
        [JsonPropertyName("for")]
        public int? For { get; set; }

        [JsonPropertyName("against")]
        public int? Against { get; set; }
    }
}
