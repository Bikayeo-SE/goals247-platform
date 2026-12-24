using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class MatchOdds
    {
        public int FixtureId { get; set; }
        public string Update { get; set; } = string.Empty;
        public List<Bookmaker> Bookmakers { get; set; } = new();
    }

    public class Bookmaker
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<Bet> Bets { get; set; } = new();
    }

    public class Bet
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty; // e.g. "Match Winner"
        public List<BetValue> Values { get; set; } = new();
    }

    public class BetValue
    {
        public string Value { get; set; } = string.Empty; // e.g. "Home", "Away", "Draw", "Over 2.5"
        public string Odd { get; set; } = string.Empty; // e.g. "1.45"
    }
}
