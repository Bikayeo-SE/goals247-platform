using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class LeagueResponse
    {
        [JsonPropertyName("league")]
        public LeagueInfo League { get; set; } = new();

        [JsonPropertyName("country")]
        public CountryInfo Country { get; set; } = new();

        [JsonPropertyName("seasons")]
        public List<SeasonInfo> Seasons { get; set; } = new();
    }

    public class SeasonInfo
    {
        [JsonPropertyName("year")]
        public int Year { get; set; }

        [JsonPropertyName("start")]
        public string Start { get; set; } = string.Empty;

        [JsonPropertyName("end")]
        public string End { get; set; } = string.Empty;

        [JsonPropertyName("current")]
        public bool Current { get; set; }
    }

    public class LeagueInfo
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;
    }

    public class CountryInfo
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("code")]
        public string Code { get; set; } = string.Empty;

        [JsonPropertyName("flag")]
        public string Flag { get; set; } = string.Empty;
    }
}
