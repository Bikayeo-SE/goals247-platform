using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MainApp.Application.DTOs;
using MainApp.Domain.Entities;

namespace MainApp.Application.Services
{
    public sealed class OracleInferenceService
    {
        public OracleInferenceResult Infer(PredictionFullDto? predictionFull, MatchOdds? odds, int topScorelines = 3)
        {
            topScorelines = Math.Clamp(topScorelines, 1, 10);

            var oddsWinner = odds == null ? null : BuildWinnerProbabilitiesFromOdds(odds);
            var algoWinner = predictionFull?.Predictions == null ? null : BuildWinnerProbabilitiesFromAlgo(predictionFull.Predictions);

            var combined = CombineWinnerProbabilities(oddsWinner, algoWinner);

            var ftFromOdds = odds == null ? Array.Empty<OracleScoreline>() : BuildCorrectScoreFromOdds(odds, "Exact Score", topScorelines);
            var htFromOdds = odds == null ? Array.Empty<OracleScoreline>() : BuildCorrectScoreFromOdds(odds, "Correct Score - First Half", topScorelines);
            var shFromOdds = odds == null ? Array.Empty<OracleScoreline>() : BuildCorrectScoreFromOdds(odds, "Correct Score - Second Half", topScorelines);

            var ftFallbackPoisson = BuildCorrectScoreFromPoisson(predictionFull?.Comparison?.PoissonDistribution, topScorelines);

            var ft = ftFromOdds.Length > 0 ? ftFromOdds : ftFallbackPoisson;
            if (ft.Length == 0 && predictionFull?.Predictions?.Goals != null)
            {
                var h = OraclePredictionHelpers.ParsePredictedScore(predictionFull.Predictions.Goals.Home);
                var a = OraclePredictionHelpers.ParsePredictedScore(predictionFull.Predictions.Goals.Away);
                if (h != null && a != null)
                {
                    ft = new[]
                    {
                        new OracleScoreline
                        {
                            Home = h.Value,
                            Away = a.Value,
                            Probability = 0,
                            Source = "predictions"
                        }
                    };
                }
            }

            var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (oddsWinner != null || ftFromOdds.Length > 0 || htFromOdds.Length > 0 || shFromOdds.Length > 0) sources.Add("odds");
            if (algoWinner != null) sources.Add("predictions");
            if (ftFromOdds.Length == 0 && ftFallbackPoisson.Length > 0) sources.Add("poisson");

            var confidenceScore = Math.Max(combined.Home, Math.Max(combined.Draw, combined.Away));
            var label = confidenceScore >= 0.60 ? "High" : confidenceScore >= 0.50 ? "Medium" : "Low";

            return new OracleInferenceResult
            {
                Consensus = new OracleConsensusProbabilities
                {
                    Home = combined.Home,
                    Draw = combined.Draw,
                    Away = combined.Away,
                    ConfidenceScore = confidenceScore,
                    ConfidenceLabel = label,
                    Sources = sources.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
                },
                Scores = new OracleScorePredictions
                {
                    FullTime = ft.ToList(),
                    HalfTime = htFromOdds.ToList(),
                    SecondHalf = shFromOdds.ToList()
                }
            };
        }

        private static WinnerProbabilities? BuildWinnerProbabilitiesFromOdds(MatchOdds odds)
        {
            var byBookmaker = new List<WinnerProbabilities>();

            foreach (var bookmaker in odds.Bookmakers ?? new List<Bookmaker>())
            {
                var bet = bookmaker.Bets?.FirstOrDefault(x => string.Equals(x.Name, "Match Winner", StringComparison.OrdinalIgnoreCase));
                if (bet == null) continue;

                var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var v in bet.Values ?? new List<BetValue>())
                {
                    var key = NormalizeWinnerKey(v.Value);
                    if (key == null) continue;

                    var p = ParseOddToProbability(v.Odd);
                    if (p == null) continue;

                    dict[key] = p.Value;
                }

                if (dict.Count == 0) continue;

                var normalized = NormalizeProbabilities(dict);
                if (normalized.TryGetValue("home", out var h) &&
                    normalized.TryGetValue("draw", out var d) &&
                    normalized.TryGetValue("away", out var a))
                {
                    byBookmaker.Add(new WinnerProbabilities(h, d, a));
                }
            }

            if (byBookmaker.Count == 0) return null;

            var homeMedian = Median(byBookmaker.Select(x => x.Home));
            var drawMedian = Median(byBookmaker.Select(x => x.Draw));
            var awayMedian = Median(byBookmaker.Select(x => x.Away));

            var sum = homeMedian + drawMedian + awayMedian;
            if (sum <= 0) return null;

            return new WinnerProbabilities(homeMedian / sum, drawMedian / sum, awayMedian / sum);
        }

        private static WinnerProbabilities? BuildWinnerProbabilitiesFromAlgo(MatchPrediction prediction)
        {
            var pHome = ParsePercent(prediction.Percent?.Home);
            var pDraw = ParsePercent(prediction.Percent?.Draw);
            var pAway = ParsePercent(prediction.Percent?.Away);

            if (pHome == null || pDraw == null || pAway == null) return null;

            var sum = pHome.Value + pDraw.Value + pAway.Value;
            if (sum <= 0) return null;

            return new WinnerProbabilities(pHome.Value / sum, pDraw.Value / sum, pAway.Value / sum);
        }

        private static WinnerProbabilities CombineWinnerProbabilities(WinnerProbabilities? odds, WinnerProbabilities? algo)
        {
            if (odds == null && algo == null) return new WinnerProbabilities(0.3333, 0.3334, 0.3333);
            if (odds != null && algo == null) return odds.Value;
            if (odds == null && algo != null) return algo.Value;

            var o = odds!.Value;
            var a = algo!.Value;

            var home = 0.65 * o.Home + 0.35 * a.Home;
            var draw = 0.65 * o.Draw + 0.35 * a.Draw;
            var away = 0.65 * o.Away + 0.35 * a.Away;
            var sum = home + draw + away;

            if (sum <= 0) return new WinnerProbabilities(0.3333, 0.3334, 0.3333);

            return new WinnerProbabilities(home / sum, draw / sum, away / sum);
        }

        private static OracleScoreline[] BuildCorrectScoreFromOdds(MatchOdds odds, string marketName, int topN)
        {
            var scorelinesByBookmaker = new List<Dictionary<(int Home, int Away), double>>();

            foreach (var bookmaker in odds.Bookmakers ?? new List<Bookmaker>())
            {
                var bet = bookmaker.Bets?.FirstOrDefault(x => string.Equals(x.Name, marketName, StringComparison.OrdinalIgnoreCase));
                if (bet == null) continue;

                var dict = new Dictionary<(int Home, int Away), double>();
                foreach (var v in bet.Values ?? new List<BetValue>())
                {
                    if (!TryParseScoreline(v.Value, out var home, out var away)) continue;
                    var p = ParseOddToProbability(v.Odd);
                    if (p == null) continue;
                    dict[(home, away)] = p.Value;
                }

                if (dict.Count == 0) continue;

                var normalized = NormalizeProbabilities(dict.ToDictionary(k => $"{k.Key.Home}:{k.Key.Away}", v => v.Value));
                var scoreDict = new Dictionary<(int Home, int Away), double>();
                foreach (var kv in normalized)
                {
                    if (!TryParseScoreline(kv.Key, out var home, out var away)) continue;
                    scoreDict[(home, away)] = kv.Value;
                }

                if (scoreDict.Count > 0) scorelinesByBookmaker.Add(scoreDict);
            }

            if (scorelinesByBookmaker.Count == 0) return Array.Empty<OracleScoreline>();

            var allKeys = scorelinesByBookmaker
                .SelectMany(d => d.Keys)
                .Distinct()
                .ToList();

            var aggregated = new Dictionary<(int Home, int Away), double>();
            foreach (var key in allKeys)
            {
                var values = new List<double>();
                foreach (var bm in scorelinesByBookmaker)
                {
                    if (bm.TryGetValue(key, out var v)) values.Add(v);
                }
                if (values.Count == 0) continue;
                aggregated[key] = Median(values);
            }

            var sum = aggregated.Values.Sum();
            if (sum <= 0) return Array.Empty<OracleScoreline>();

            var normalizedAgg = aggregated.ToDictionary(k => k.Key, v => v.Value / sum);

            return normalizedAgg
                .OrderByDescending(x => x.Value)
                .Take(topN)
                .Select(x => new OracleScoreline
                {
                    Home = x.Key.Home,
                    Away = x.Key.Away,
                    Probability = x.Value,
                    Source = "odds"
                })
                .ToArray();
        }

        private static OracleScoreline[] BuildCorrectScoreFromPoisson(PoissonDistributionDto? poisson, int topN)
        {
            if (poisson == null) return Array.Empty<OracleScoreline>();

            var homeDist = ParsePoissonDistribution(poisson.Home);
            var awayDist = ParsePoissonDistribution(poisson.Away);

            if (homeDist.Count == 0 || awayDist.Count == 0) return Array.Empty<OracleScoreline>();

            var maxGoals = Math.Min(7, Math.Max(homeDist.Keys.Max(), awayDist.Keys.Max()));
            maxGoals = Math.Clamp(maxGoals, 1, 7);

            var scoreline = new Dictionary<(int Home, int Away), double>();
            for (var h = 0; h <= maxGoals; h++)
            {
                if (!homeDist.TryGetValue(h, out var ph)) continue;
                for (var a = 0; a <= maxGoals; a++)
                {
                    if (!awayDist.TryGetValue(a, out var pa)) continue;
                    scoreline[(h, a)] = ph * pa;
                }
            }

            var sum = scoreline.Values.Sum();
            if (sum <= 0) return Array.Empty<OracleScoreline>();

            return scoreline
                .Select(kv => new { kv.Key, P = kv.Value / sum })
                .OrderByDescending(x => x.P)
                .Take(topN)
                .Select(x => new OracleScoreline
                {
                    Home = x.Key.Home,
                    Away = x.Key.Away,
                    Probability = x.P,
                    Source = "poisson"
                })
                .ToArray();
        }

        private static Dictionary<int, double> ParsePoissonDistribution(Dictionary<string, string> dict)
        {
            var parsed = new Dictionary<int, double>();
            foreach (var kv in dict)
            {
                if (!int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var goalCount)) continue;
                var p = ParsePercent(kv.Value);
                if (p == null) continue;
                if (p.Value < 0) continue;
                parsed[goalCount] = p.Value;
            }

            var sum = parsed.Values.Sum();
            if (sum <= 0) return new Dictionary<int, double>();

            return parsed.ToDictionary(k => k.Key, v => v.Value / sum);
        }

        private static bool TryParseScoreline(string value, out int home, out int away)
        {
            home = 0;
            away = 0;
            if (string.IsNullOrWhiteSpace(value)) return false;
            var parts = value.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out home)) return false;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out away)) return false;
            if (home < 0 || away < 0) return false;
            return true;
        }

        private static string? NormalizeWinnerKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var v = value.Trim().ToLowerInvariant();
            if (v == "home") return "home";
            if (v == "draw") return "draw";
            if (v == "away") return "away";
            return null;
        }

        private static double? ParseOddToProbability(string odd)
        {
            if (string.IsNullOrWhiteSpace(odd)) return null;
            if (!double.TryParse(odd, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
            if (d <= 0) return null;
            return 1.0 / d;
        }

        private static double? ParsePercent(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var trimmed = value.Trim();
            if (trimmed.EndsWith("%", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }
            if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
            if (d > 1.0) d /= 100.0;
            return d;
        }

        private static Dictionary<string, double> NormalizeProbabilities(Dictionary<string, double> dict)
        {
            var sum = dict.Values.Sum();
            if (sum <= 0) return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            return dict.ToDictionary(k => k.Key, v => v.Value / sum, StringComparer.OrdinalIgnoreCase);
        }

        private static double Median(IEnumerable<double> values)
        {
            var list = values.OrderBy(x => x).ToList();
            if (list.Count == 0) return 0;
            var mid = list.Count / 2;
            if (list.Count % 2 == 1) return list[mid];
            return (list[mid - 1] + list[mid]) / 2.0;
        }

        private readonly record struct WinnerProbabilities(double Home, double Draw, double Away);
    }

    public sealed class OracleInferenceResult
    {
        public OracleConsensusProbabilities Consensus { get; set; } = new();
        public OracleScorePredictions Scores { get; set; } = new();
    }

    public sealed class OracleConsensusProbabilities
    {
        public double Home { get; set; }
        public double Draw { get; set; }
        public double Away { get; set; }
        public double ConfidenceScore { get; set; }
        public string ConfidenceLabel { get; set; } = "Low";
        public List<string> Sources { get; set; } = new();
    }

    public sealed class OracleScorePredictions
    {
        public List<OracleScoreline> FullTime { get; set; } = new();
        public List<OracleScoreline> HalfTime { get; set; } = new();
        public List<OracleScoreline> SecondHalf { get; set; } = new();
    }

    public sealed class OracleScoreline
    {
        public int Home { get; set; }
        public int Away { get; set; }
        public double Probability { get; set; }
        public string Source { get; set; } = "unknown";
    }
}
