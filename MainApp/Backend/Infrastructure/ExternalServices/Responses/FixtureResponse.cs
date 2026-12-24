using System;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class FixtureResponse
    {
        [JsonPropertyName("fixture")]
        public FixtureInfo Fixture { get; set; } = new();

        [JsonPropertyName("league")]
        public FixtureLeagueInfo League { get; set; } = new();

        [JsonPropertyName("teams")]
        public FixtureTeamsInfo Teams { get; set; } = new();

        [JsonPropertyName("goals")]
        public FixtureGoalsInfo Goals { get; set; } = new();
    }

    public class FixtureInfo
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("referee")]
        public string Referee { get; set; } = string.Empty;

        [JsonPropertyName("timezone")]
        public string Timezone { get; set; } = string.Empty;

        [JsonPropertyName("date")]
        public DateTime Date { get; set; }

        [JsonPropertyName("venue")]
        public FixtureVenueInfo Venue { get; set; } = new();

        [JsonPropertyName("status")]
        public FixtureStatusInfo Status { get; set; } = new();
    }

    public class FixtureVenueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("city")]
        public string City { get; set; } = string.Empty;
    }

    public class FixtureStatusInfo
    {
        [JsonPropertyName("long")]
        public string Long { get; set; } = string.Empty;

        [JsonPropertyName("short")]
        public string Short { get; set; } = string.Empty;

        [JsonPropertyName("elapsed")]
        public int? Elapsed { get; set; }
    }

    public class FixtureLeagueInfo
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("season")]
        public int Season { get; set; }

        [JsonPropertyName("round")]
        public string Round { get; set; } = string.Empty;
    }

    public class FixtureTeamsInfo
    {
        [JsonPropertyName("home")]
        public FixtureTeamDetail Home { get; set; } = new();

        [JsonPropertyName("away")]
        public FixtureTeamDetail Away { get; set; } = new();
    }

    public class FixtureTeamDetail
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;

        [JsonPropertyName("winner")]
        public bool? Winner { get; set; }
    }

    public class FixtureGoalsInfo
    {
        [JsonPropertyName("home")]
        public int? Home { get; set; }

        [JsonPropertyName("away")]
        public int? Away { get; set; }
    }
}
