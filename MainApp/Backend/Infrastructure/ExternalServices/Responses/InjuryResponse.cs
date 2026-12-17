using System;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public sealed class InjuryResponse
    {
        [JsonPropertyName("player")]
        public InjuryPlayerInfo Player { get; set; } = new();

        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("fixture")]
        public InjuryFixtureInfo Fixture { get; set; } = new();

        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("reason")]
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class InjuryPlayerInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public sealed class InjuryFixtureInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("date")]
        public DateTime? Date { get; set; }
    }
}
