using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class CoachApiResponse
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("firstname")]
        public string? FirstName { get; set; }

        [JsonPropertyName("lastname")]
        public string? LastName { get; set; }

        [JsonPropertyName("age")]
        public int? Age { get; set; }

        [JsonPropertyName("nationality")]
        public string? Nationality { get; set; }

        [JsonPropertyName("height")]
        public string? Height { get; set; }

        [JsonPropertyName("weight")]
        public string? Weight { get; set; }

        [JsonPropertyName("photo")]
        public string? Photo { get; set; }

        [JsonPropertyName("birth")]
        public CoachBirthInfo? Birth { get; set; }

        [JsonPropertyName("team")]
        public CoachTeamInfo? Team { get; set; }

        [JsonPropertyName("career")]
        public List<CoachCareerInfo> Career { get; set; } = new();
    }

    public class CoachBirthInfo
    {
        [JsonPropertyName("date")]
        public string? Date { get; set; }

        [JsonPropertyName("place")]
        public string? Place { get; set; }

        [JsonPropertyName("country")]
        public string? Country { get; set; }
    }

    public class CoachTeamInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;
    }

    public class CoachCareerInfo
    {
        [JsonPropertyName("team")]
        public CoachTeamInfo Team { get; set; } = new();

        [JsonPropertyName("start")]
        public string? Start { get; set; }

        [JsonPropertyName("end")]
        public string? End { get; set; }
    }
}
