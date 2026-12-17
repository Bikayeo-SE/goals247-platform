using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class ApiFootballResponse<T>
    {
        [JsonPropertyName("get")]
        public string Get { get; set; } = string.Empty;

        [JsonPropertyName("parameters")]
        public object? Parameters { get; set; } // Changed from Dictionary<string, string> to object?

        [JsonPropertyName("errors")]
        public object? Errors { get; set; }

        [JsonPropertyName("results")]
        public int Results { get; set; }

        [JsonPropertyName("paging")]
        public Paging Paging { get; set; } = new();

        [JsonPropertyName("response")]
        public List<T> Response { get; set; } = new();
    }

    public class Paging
    {
        [JsonPropertyName("current")]
        public int Current { get; set; }

        [JsonPropertyName("total")]
        public int Total { get; set; }
    }
}
