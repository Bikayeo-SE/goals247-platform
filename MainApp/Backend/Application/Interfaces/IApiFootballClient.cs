using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Domain.Entities;

namespace MainApp.Application.Interfaces
{
    public interface IApiFootballClient
    {
        Task<IEnumerable<Country>> GetCountriesAsync(CancellationToken cancellationToken = default);
        Task<IEnumerable<League>> GetLeaguesAsync(CancellationToken cancellationToken = default);
        Task<IEnumerable<Team>> GetTeamsAsync(int leagueId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<(Team Team, Venue Venue)>> GetTeamsWithVenuesAsync(int leagueId, int season, CancellationToken cancellationToken = default);
        Task<(Team Team, Venue Venue)?> GetTeamByIdAsync(int teamId, CancellationToken cancellationToken = default);
        Task<IEnumerable<Player>> GetPlayersByTeamAsync(int teamId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<PlayerScorer>> GetTopScorersAsync(int leagueId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<Coach>> GetCoachesByTeamAsync(int teamId, CancellationToken cancellationToken = default);
        Task<Player?> GetPlayerByIdAsync(int playerId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<Venue>> GetVenuesAsync(int countryId, CancellationToken cancellationToken = default);
        Task<IEnumerable<Fixture>> GetFixturesByDateAsync(DateTime date, CancellationToken cancellationToken = default);
        Task<IEnumerable<Fixture>> GetFixturesByLeagueAsync(int leagueId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<Fixture>> GetLiveFixturesAsync(CancellationToken cancellationToken = default);
        Task<Fixture?> GetFixtureByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<MatchDetails?> GetMatchDetailsAsync(int fixtureId, CancellationToken cancellationToken = default);
        Task<Standing?> GetStandingsAsync(int leagueId, int season, CancellationToken cancellationToken = default);
        Task<IEnumerable<InjuryReport>> GetInjuriesByLeagueAsync(int leagueId, int season, DateTime date, CancellationToken cancellationToken = default);
        
        Task<MatchPrediction?> GetPredictionAsync(int fixtureId, CancellationToken cancellationToken = default);
        Task<PredictionFullDto?> GetPredictionFullAsync(int fixtureId, CancellationToken cancellationToken = default);
        Task<MatchOdds?> GetOddsAsync(int fixtureId, CancellationToken cancellationToken = default);
        Task<MatchH2H?> GetH2HAsync(string h2hId, CancellationToken cancellationToken = default);
    }
}
