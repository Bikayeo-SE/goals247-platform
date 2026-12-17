using MainApp.Application.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MainApp.Tests
{
    [TestClass]
    public sealed class OraclePredictionHelpersTests
    {
        [TestMethod]
        public void ParsePredictedScore_ReturnsNull_OnNull()
        {
            Assert.IsNull(OraclePredictionHelpers.ParsePredictedScore(null));
        }

        [TestMethod]
        public void ParsePredictedScore_ReturnsNull_OnWhitespace()
        {
            Assert.IsNull(OraclePredictionHelpers.ParsePredictedScore(" "));
        }

        [TestMethod]
        public void ParsePredictedScore_RoundsAwayFromZero()
        {
            Assert.AreEqual(2, OraclePredictionHelpers.ParsePredictedScore("1.5"));
            Assert.AreEqual(2, OraclePredictionHelpers.ParsePredictedScore("1.6"));
            Assert.AreEqual(1, OraclePredictionHelpers.ParsePredictedScore("1.4"));
        }

        [TestMethod]
        public void ParsePredictedScore_ParsesInvariantCulture()
        {
            Assert.AreEqual(1, OraclePredictionHelpers.ParsePredictedScore("1.2"));
        }

        [TestMethod]
        public void ParsePredictedScore_ReturnsNull_OnInvalid()
        {
            Assert.IsNull(OraclePredictionHelpers.ParsePredictedScore("abc"));
        }
    }
}

