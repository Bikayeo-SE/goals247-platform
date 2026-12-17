using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class PredictionResponse
    {
        [JsonPropertyName("predictions")]
        public PredictionDetailInfo Predictions { get; set; } = new();
    }

    public class PredictionDetailInfo
    {
        [JsonPropertyName("winner")]
        public PredictionWinnerInfo Winner { get; set; } = new();

        [JsonPropertyName("win_or_draw")]
        public bool WinOrDraw { get; set; }

        [JsonPropertyName("under_over")]
        public string UnderOver { get; set; } = string.Empty;

        [JsonPropertyName("goals")]
        public PredictionGoalsInfo Goals { get; set; } = new();

        [JsonPropertyName("advice")]
        public string Advice { get; set; } = string.Empty;

        [JsonPropertyName("percent")]
        public PredictionPercentInfo Percent { get; set; } = new();
    }

    public class PredictionWinnerInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("comment")]
        public string Comment { get; set; } = string.Empty;
    }

    public class PredictionGoalsInfo
    {
        [JsonPropertyName("home")]
        public string Home { get; set; } = string.Empty;

        [JsonPropertyName("away")]
        public string Away { get; set; } = string.Empty;
    }

    public class PredictionPercentInfo
    {
        [JsonPropertyName("home")]
        public string Home { get; set; } = string.Empty;

        [JsonPropertyName("draw")]
        public string Draw { get; set; } = string.Empty;

        [JsonPropertyName("away")]
        public string Away { get; set; } = string.Empty;
    }
}
