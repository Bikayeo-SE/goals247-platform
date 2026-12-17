using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class TeamResponse
    {
        [JsonPropertyName("team")]
        public TeamInfo Team { get; set; } = new();

        [JsonPropertyName("venue")]
        public VenueInfo Venue { get; set; } = new();
    }

    public class TeamInfo
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("code")]
        public string Code { get; set; } = string.Empty;

        [JsonPropertyName("country")]
        public string Country { get; set; } = string.Empty;

        [JsonPropertyName("founded")]
        public int? Founded { get; set; }

        [JsonPropertyName("national")]
        public bool National { get; set; }

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;
    }

    public class VenueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("address")]
        public string Address { get; set; } = string.Empty;

        [JsonPropertyName("city")]
        public string City { get; set; } = string.Empty;

        [JsonPropertyName("capacity")]
        public int? Capacity { get; set; }

        [JsonPropertyName("surface")]
        public string Surface { get; set; } = string.Empty;

        [JsonPropertyName("image")]
        public string Image { get; set; } = string.Empty;
    }
}
