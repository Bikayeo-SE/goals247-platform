using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class MatchPrediction
    {
        public int FixtureId { get; set; }
        public PredictionWinner Winner { get; set; } = new();
        public bool WinOrDraw { get; set; }
        public string UnderOver { get; set; } = string.Empty;
        public PredictionGoals Goals { get; set; } = new();
        public string Advice { get; set; } = string.Empty;
        public PredictionPercent Percent { get; set; } = new();
    }

    public class PredictionWinner
    {
        public int? Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Comment { get; set; } = string.Empty;
    }

    public class PredictionGoals
    {
        public string Home { get; set; } = string.Empty;
        public string Away { get; set; } = string.Empty;
    }

    public class PredictionPercent
    {
        public string Home { get; set; } = string.Empty;
        public string Draw { get; set; } = string.Empty;
        public string Away { get; set; } = string.Empty;
    }
}
