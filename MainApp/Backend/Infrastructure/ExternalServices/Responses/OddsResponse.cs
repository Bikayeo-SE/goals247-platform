using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class OddsResponse
    {
        [JsonPropertyName("fixture")]
        public OddsFixtureInfo Fixture { get; set; } = new();

        [JsonPropertyName("update")]
        public string Update { get; set; } = string.Empty;

        [JsonPropertyName("bookmakers")]
        public List<OddsBookmakerInfo> Bookmakers { get; set; } = new();
    }

    public class OddsFixtureInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }
    }

    public class OddsBookmakerInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("bets")]
        public List<OddsBetInfo> Bets { get; set; } = new();
    }

    public class OddsBetInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("values")]
        public List<OddsBetValueInfo> Values { get; set; } = new();
    }

    public class OddsBetValueInfo
    {
        [JsonPropertyName("value")]
        public object? Value { get; set; }

        [JsonPropertyName("odd")]
        public string Odd { get; set; } = string.Empty;
    }
}
