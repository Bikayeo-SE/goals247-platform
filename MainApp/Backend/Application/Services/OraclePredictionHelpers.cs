using System;
using System.Globalization;

namespace MainApp.Application.Services
{
    public static class OraclePredictionHelpers
    {
        public static int? ParsePredictedScore(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
            return (int)Math.Round(d, MidpointRounding.AwayFromZero);
        }
    }
}

