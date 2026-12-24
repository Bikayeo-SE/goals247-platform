using System;
using System.Collections.Generic;
using MainApp.Application.DTOs;
using MainApp.Application.Services;
using MainApp.Domain.Entities;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MainApp.Tests
{
    [TestClass]
    public sealed class OracleInferenceServiceTests
    {
        [TestMethod]
        public void Infer_CombinesOddsAndAlgo_WithWeights()
        {
            var odds = new MatchOdds
            {
                FixtureId = 1,
                Update = DateTime.UtcNow.ToString("O"),
                Bookmakers = new List<Bookmaker>
                {
                    new Bookmaker
                    {
                        Id = 1,
                        Name = "B1",
                        Bets = new List<Bet>
                        {
                            new Bet
                            {
                                Id = 1,
                                Name = "Match Winner",
                                Values = new List<BetValue>
                                {
                                    new BetValue { Value = "Home", Odd = "2.0" },
                                    new BetValue { Value = "Draw", Odd = "3.0" },
                                    new BetValue { Value = "Away", Odd = "4.0" }
                                }
                            },
                            new Bet
                            {
                                Id = 2,
                                Name = "Exact Score",
                                Values = new List<BetValue>
                                {
                                    new BetValue { Value = "1:0", Odd = "7.0" },
                                    new BetValue { Value = "0:0", Odd = "8.0" }
                                }
                            }
                        }
                    },
                    new Bookmaker
                    {
                        Id = 2,
                        Name = "B2",
                        Bets = new List<Bet>
                        {
                            new Bet
                            {
                                Id = 1,
                                Name = "Match Winner",
                                Values = new List<BetValue>
                                {
                                    new BetValue { Value = "Home", Odd = "1.8" },
                                    new BetValue { Value = "Draw", Odd = "3.2" },
                                    new BetValue { Value = "Away", Odd = "4.2" }
                                }
                            },
                            new Bet
                            {
                                Id = 2,
                                Name = "Exact Score",
                                Values = new List<BetValue>
                                {
                                    new BetValue { Value = "1:0", Odd = "6.5" },
                                    new BetValue { Value = "0:0", Odd = "9.0" }
                                }
                            }
                        }
                    }
                }
            };

            var prediction = new MatchPrediction
            {
                FixtureId = 1,
                Percent = new PredictionPercent
                {
                    Home = "10%",
                    Draw = "20%",
                    Away = "70%"
                }
            };

            var predictionFull = new PredictionFullDto
            {
                FixtureId = 1,
                Predictions = prediction
            };

            var svc = new OracleInferenceService();
            var result = svc.Infer(predictionFull, odds, topScorelines: 3);

            Assert.IsTrue(result.Consensus.Home > 0);
            Assert.IsTrue(result.Consensus.Draw > 0);
            Assert.IsTrue(result.Consensus.Away > 0);
            Assert.AreEqual("Low", result.Consensus.ConfidenceLabel);
            Assert.AreEqual(2, result.Consensus.Sources.Count);
            Assert.IsTrue(result.Consensus.Sources.Contains("odds"));
            Assert.IsTrue(result.Consensus.Sources.Contains("predictions"));

            Assert.IsTrue(result.Scores.FullTime.Count > 0);
            Assert.AreEqual(1, result.Scores.FullTime[0].Home);
            Assert.AreEqual(0, result.Scores.FullTime[0].Away);
            Assert.AreEqual("odds", result.Scores.FullTime[0].Source);
        }

        [TestMethod]
        public void Infer_FallsBackToPoisson_WhenExactScoreMissing()
        {
            var odds = new MatchOdds
            {
                FixtureId = 2,
                Bookmakers = new List<Bookmaker>
                {
                    new Bookmaker
                    {
                        Id = 1,
                        Name = "B1",
                        Bets = new List<Bet>
                        {
                            new Bet
                            {
                                Id = 1,
                                Name = "Match Winner",
                                Values = new List<BetValue>
                                {
                                    new BetValue { Value = "Home", Odd = "2.0" },
                                    new BetValue { Value = "Draw", Odd = "3.0" },
                                    new BetValue { Value = "Away", Odd = "4.0" }
                                }
                            }
                        }
                    }
                }
            };

            var predictionFull = new PredictionFullDto
            {
                FixtureId = 2,
                Predictions = new MatchPrediction
                {
                    FixtureId = 2,
                    Percent = new PredictionPercent { Home = "33%", Draw = "34%", Away = "33%" }
                },
                Comparison = new PredictionComparisonDto
                {
                    PoissonDistribution = new PoissonDistributionDto
                    {
                        Home = new Dictionary<string, string> { ["0"] = "50%", ["1"] = "50%" },
                        Away = new Dictionary<string, string> { ["0"] = "100%" }
                    }
                }
            };

            var svc = new OracleInferenceService();
            var result = svc.Infer(predictionFull, odds, topScorelines: 2);

            Assert.AreEqual(2, result.Scores.FullTime.Count);
            Assert.AreEqual("poisson", result.Scores.FullTime[0].Source);
            Assert.IsTrue(result.Consensus.Sources.Contains("poisson"));
        }
    }
}
