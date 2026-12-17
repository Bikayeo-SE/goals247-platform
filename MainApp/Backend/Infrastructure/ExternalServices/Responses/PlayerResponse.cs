using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MainApp.Infrastructure.ExternalServices.Responses
{
    public class PlayerResponse
    {
        [JsonPropertyName("player")]
        public PlayerInfo Player { get; set; } = new();

        [JsonPropertyName("statistics")]
        public List<PlayerStatisticsInfo> Statistics { get; set; } = new();
    }

    public class PlayerInfo
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("age")]
        public int? Age { get; set; }

        [JsonPropertyName("nationality")]
        public string Nationality { get; set; } = string.Empty;

        [JsonPropertyName("height")]
        public string Height { get; set; } = string.Empty;

        [JsonPropertyName("weight")]
        public string Weight { get; set; } = string.Empty;

        [JsonPropertyName("photo")]
        public string Photo { get; set; } = string.Empty;
    }

    public class PlayerStatisticsInfo
    {
        [JsonPropertyName("team")]
        public EventTeamInfo Team { get; set; } = new();

        [JsonPropertyName("league")]
        public EventLeagueInfo League { get; set; } = new();

        [JsonPropertyName("games")]
        public GamesInfo Games { get; set; } = new();

        [JsonPropertyName("goals")]
        public GoalsInfo Goals { get; set; } = new();

        [JsonPropertyName("passes")]
        public PassesInfo Passes { get; set; } = new();

        [JsonPropertyName("tackles")]
        public TacklesInfo Tackles { get; set; } = new();

        [JsonPropertyName("duels")]
        public DuelsInfo Duels { get; set; } = new();

        [JsonPropertyName("dribbles")]
        public DribblesInfo Dribbles { get; set; } = new();

        [JsonPropertyName("fouls")]
        public FoulsInfo Fouls { get; set; } = new();

        [JsonPropertyName("cards")]
        public CardsInfo Cards { get; set; } = new();

        [JsonPropertyName("penalty")]
        public PenaltyInfo Penalty { get; set; } = new();
    }

    public class EventLeagueInfo
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }
        
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
        
        [JsonPropertyName("country")]
        public string Country { get; set; } = string.Empty;
        
        [JsonPropertyName("logo")]
        public string Logo { get; set; } = string.Empty;
        
        [JsonPropertyName("season")]
        public object? Season { get; set; } // It can be string or int sometimes
    }

    public class GamesInfo
    {
        [JsonPropertyName("appearences")]
        public int? Appearences { get; set; }

        [JsonPropertyName("lineups")]
        public int? Lineups { get; set; }

        [JsonPropertyName("minutes")]
        public int? Minutes { get; set; }

        [JsonPropertyName("number")]
        public int? Number { get; set; }

        [JsonPropertyName("position")]
        public string Position { get; set; } = string.Empty;

        [JsonPropertyName("rating")]
        public string Rating { get; set; } = string.Empty;
        
        [JsonPropertyName("captain")]
        public bool? Captain { get; set; }
    }

    public class GoalsInfo
    {
        [JsonPropertyName("total")]
        public int? Total { get; set; }

        [JsonPropertyName("conceded")]
        public int? Conceded { get; set; }

        [JsonPropertyName("assists")]
        public int? Assists { get; set; }

        [JsonPropertyName("saves")]
        public int? Saves { get; set; }
    }

    public class PassesInfo
    {
        [JsonPropertyName("total")]
        public int? Total { get; set; }

        [JsonPropertyName("key")]
        public int? Key { get; set; }

        [JsonPropertyName("accuracy")]
        public int? Accuracy { get; set; }
    }

    public class TacklesInfo
    {
        [JsonPropertyName("total")]
        public int? Total { get; set; }

        [JsonPropertyName("blocks")]
        public int? Blocks { get; set; }

        [JsonPropertyName("interceptions")]
        public int? Interceptions { get; set; }
    }

    public class DuelsInfo
    {
        [JsonPropertyName("total")]
        public int? Total { get; set; }

        [JsonPropertyName("won")]
        public int? Won { get; set; }
    }

    public class DribblesInfo
    {
        [JsonPropertyName("attempts")]
        public int? Attempts { get; set; }

        [JsonPropertyName("success")]
        public int? Success { get; set; }
        
        [JsonPropertyName("past")]
        public int? Past { get; set; }
    }

    public class FoulsInfo
    {
        [JsonPropertyName("drawn")]
        public int? Drawn { get; set; }

        [JsonPropertyName("committed")]
        public int? Committed { get; set; }
    }

    public class CardsInfo
    {
        [JsonPropertyName("yellow")]
        public int? Yellow { get; set; }

        [JsonPropertyName("yellowred")]
        public int? Yellowred { get; set; }

        [JsonPropertyName("red")]
        public int? Red { get; set; }
    }

    public class PenaltyInfo
    {
        [JsonPropertyName("won")]
        public int? Won { get; set; }

        [JsonPropertyName("commited")]
        public int? Commited { get; set; }

        [JsonPropertyName("scored")]
        public int? Scored { get; set; }

        [JsonPropertyName("missed")]
        public int? Missed { get; set; }
        
        [JsonPropertyName("saved")]
        public int? Saved { get; set; }
    }
}
