using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Exceptions;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MainApp.Infrastructure.ExternalServices.Responses;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MainApp.Infrastructure.ExternalServices
{
    public class ApiFootballClient : IApiFootballClient
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly HttpClient _httpClient;
        private readonly IApiFootballRateLimitState _rateLimitState;
        private readonly ApiFootballHttpClientOptions _options;
        private readonly ILogger<ApiFootballClient> _logger;
        private static readonly TimeSpan RateLimitBlockDurationFallback = TimeSpan.FromHours(1);
        private static readonly TimeSpan RateLimitBlockDurationMin = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan RateLimitBlockDurationMax = TimeSpan.FromHours(24);

        public ApiFootballClient(
            HttpClient httpClient,
            IApiFootballRateLimitState rateLimitState,
            IOptions<ApiFootballHttpClientOptions> options,
            ILogger<ApiFootballClient> logger)
        {
            _httpClient = httpClient;
            _rateLimitState = rateLimitState;
            _options = options.Value;
            _logger = logger;
        }

        private async Task<ApiFootballResponse<T>> GetEnvelopeAsync<T>(string endpoint, CancellationToken cancellationToken = default)
        {
            Exception? lastException = null;

            for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    try
                    {
                        var blockedUntilUtc = await _rateLimitState.GetBlockedUntilUtcAsync();
                        if (blockedUntilUtc != null && blockedUntilUtc > DateTimeOffset.UtcNow)
                        {
                            throw new ApiFootballRateLimitException(blockedUntilUtc.Value, endpoint, 429);
                        }
                    }
                    catch (ApiFootballRateLimitException)
                    {
                        throw;
                    }
                    catch
                    {
                    }

                    using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                    using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        var untilUtc = ResolveRateLimitUntilUtc(response) ?? DateTimeOffset.UtcNow.Add(RateLimitBlockDurationFallback);

                        try
                        {
                            var existing = await _rateLimitState.GetBlockedUntilUtcAsync();
                            if (existing != null && existing > untilUtc)
                            {
                                untilUtc = existing.Value;
                            }

                            await _rateLimitState.SetBlockedUntilUtcAsync(untilUtc);
                        }
                        catch
                        {
                        }

                        throw new ApiFootballRateLimitException(untilUtc, endpoint, (int)response.StatusCode);
                    }

                    response.EnsureSuccessStatusCode();

                    var json = await response.Content.ReadAsStringAsync(cancellationToken);
                    var result = JsonSerializer.Deserialize<ApiFootballResponse<T>>(json, JsonOptions);
                    return result ?? new ApiFootballResponse<T>();
                }
                catch (ApiFootballRateLimitException)
                {
                    throw;
                }
                catch (Exception ex) when (IsTransient(ex, cancellationToken))
                {
                    lastException = ex;
                    if (attempt >= _options.MaxRetries)
                    {
                        break;
                    }

                    var delay = ComputeRetryDelay(attempt);
                    _logger.LogWarning(ex, "API-Football request failed (attempt {Attempt}/{MaxAttempts}) for {Endpoint}. Retrying in {DelayMs}ms.", attempt + 1, _options.MaxRetries + 1, endpoint, (int)delay.TotalMilliseconds);
                    await Task.Delay(delay, cancellationToken);
                }
            }

            throw lastException ?? new HttpRequestException($"API-Football request failed for endpoint: {endpoint}");
        }

        private async Task<List<T>> GetAsync<T>(string endpoint, CancellationToken cancellationToken = default)
        {
            var envelope = await GetEnvelopeAsync<T>(endpoint, cancellationToken);
            return envelope.Response ?? new List<T>();
        }

        private static bool IsTransient(Exception ex, CancellationToken cancellationToken)
        {
            if (ex is OperationCanceledException)
            {
                return !cancellationToken.IsCancellationRequested;
            }

            return ex is HttpRequestException || ex is IOException;
        }

        private TimeSpan ComputeRetryDelay(int attempt)
        {
            var exp = Math.Pow(2, attempt);
            var backoffMs = (int)Math.Min(_options.MaxDelayMs, _options.BaseDelayMs * exp);
            var jitterMs = Random.Shared.Next(0, _options.JitterMs + 1);
            return TimeSpan.FromMilliseconds(backoffMs + jitterMs);
        }

        private static DateTimeOffset? ResolveRateLimitUntilUtc(HttpResponseMessage response)
        {
            var now = response.Headers.Date?.ToUniversalTime() ?? DateTimeOffset.UtcNow;

            if (TryGetHeaderValue(response, "Retry-After", out var retryAfterRaw))
            {
                if (int.TryParse(retryAfterRaw, out var seconds))
                {
                    return ClampUntilUtc(now.AddSeconds(seconds));
                }

                if (DateTimeOffset.TryParse(retryAfterRaw, out var retryAfterDate))
                {
                    return ClampUntilUtc(retryAfterDate.ToUniversalTime());
                }
            }

            if (TryGetHeaderValue(response, "X-RateLimit-Reset", out var resetRaw))
            {
                if (long.TryParse(resetRaw, out var epoch))
                {
                    try
                    {
                        var resetUtc = epoch > 10_000_000_000
                            ? DateTimeOffset.FromUnixTimeMilliseconds(epoch)
                            : DateTimeOffset.FromUnixTimeSeconds(epoch);
                        return ClampUntilUtc(resetUtc);
                    }
                    catch
                    {
                    }
                }
            }

            if (TryGetHeaderValue(response, "X-RateLimit-Remaining", out var perMinuteRemainingRaw))
            {
                if (int.TryParse(perMinuteRemainingRaw, out var remainingPerMinute) && remainingPerMinute <= 0)
                {
                    return ClampUntilUtc(now.AddMinutes(1));
                }
            }

            if (TryGetHeaderValue(response, "x-ratelimit-requests-remaining", out var dailyRemainingRaw))
            {
                if (int.TryParse(dailyRemainingRaw, out var remainingDaily) && remainingDaily <= 0)
                {
                    var nextUtcMidnight = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
                    return ClampUntilUtc(nextUtcMidnight.AddMinutes(1));
                }
            }

            return null;
        }

        private static bool TryGetHeaderValue(HttpResponseMessage response, string headerName, out string value)
        {
            value = string.Empty;

            if (response.Headers.TryGetValues(headerName, out var values))
            {
                value = values.FirstOrDefault() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(value)) return true;
            }

            if (response.Content != null && response.Content.Headers.TryGetValues(headerName, out var contentValues))
            {
                value = contentValues.FirstOrDefault() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(value)) return true;
            }

            return false;
        }

        private static DateTimeOffset ClampUntilUtc(DateTimeOffset untilUtc)
        {
            var now = DateTimeOffset.UtcNow;
            var min = now.Add(RateLimitBlockDurationMin);
            var max = now.Add(RateLimitBlockDurationMax);

            if (untilUtc < min) return min;
            if (untilUtc > max) return max;
            return untilUtc;
        }

        public async Task<IEnumerable<Country>> GetCountriesAsync(CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<CountryResponse>("countries", cancellationToken);
            return data.Select(c => new Country
            {
                Name = c.Name,
                Code = c.Code ?? "UNK",
                Flag = c.Flag
            });
        }

        public async Task<IEnumerable<League>> GetLeaguesAsync(CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<LeagueResponse>("leagues", cancellationToken);
            return data.Select(l => new League
            {
                Id = l.League.Id,
                Name = l.League.Name,
                Type = l.League.Type,
                Logo = l.League.Logo,
                CountryCode = l.Country.Code ?? "UNK",
                Seasons = l.Seasons.Select(s => new MainApp.Domain.Entities.Season 
                {
                    Year = s.Year,
                    StartDate = DateTime.TryParse(s.Start, out var start) ? start : DateTime.MinValue,
                    EndDate = DateTime.TryParse(s.End, out var end) ? end : DateTime.MinValue,
                    Current = s.Current
                }).ToList()
            });
        }

        public async Task<IEnumerable<(Team Team, Venue Venue)>> GetTeamsWithVenuesAsync(int leagueId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<TeamResponse>($"teams?league={leagueId}&season={season}", cancellationToken);
            return data.Select(t => (
                new Team
                {
                    Id = t.Team.Id,
                    Name = t.Team.Name,
                    Code = t.Team.Code,
                    Country = t.Team.Country,
                    Founded = t.Team.Founded ?? 0,
                    National = t.Team.National,
                    Logo = t.Team.Logo,
                    VenueId = t.Venue.Id
                },
                new Venue
                {
                    Id = t.Venue.Id ?? 0,
                    Name = t.Venue.Name,
                    Address = t.Venue.Address,
                    City = t.Venue.City,
                    Capacity = t.Venue.Capacity ?? 0,
                    Surface = t.Venue.Surface,
                    Image = t.Venue.Image
                }
            ));
        }

        public async Task<IEnumerable<Team>> GetTeamsAsync(int leagueId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetTeamsWithVenuesAsync(leagueId, season, cancellationToken);
            return data.Select(x => x.Team);
        }

        public async Task<(Team Team, Venue Venue)?> GetTeamByIdAsync(int teamId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<TeamResponse>($"teams?id={teamId}", cancellationToken);
            var t = data.FirstOrDefault();

            if (t == null) return null;

            return (
                new Team
                {
                    Id = t.Team.Id,
                    Name = t.Team.Name,
                    Code = t.Team.Code,
                    Country = t.Team.Country,
                    Founded = t.Team.Founded ?? 0,
                    National = t.Team.National,
                    Logo = t.Team.Logo,
                    VenueId = t.Venue.Id
                },
                new Venue
                {
                    Id = t.Venue.Id ?? 0,
                    Name = t.Venue.Name,
                    Address = t.Venue.Address,
                    City = t.Venue.City,
                    Capacity = t.Venue.Capacity ?? 0,
                    Surface = t.Venue.Surface,
                    Image = t.Venue.Image
                }
            );
        }

        public async Task<IEnumerable<PlayerScorer>> GetTopScorersAsync(int leagueId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<PlayerResponse>($"players/topscorers?league={leagueId}&season={season}", cancellationToken);
            
            return data.Select(p => new PlayerScorer
            {
                PlayerId = p.Player.Id,
                PlayerName = p.Player.Name,
                TeamId = p.Statistics.FirstOrDefault()?.Team.Id ?? 0,
                TeamName = p.Statistics.FirstOrDefault()?.Team.Name ?? string.Empty,
                Goals = p.Statistics.FirstOrDefault()?.Goals.Total ?? 0,
                Assists = p.Statistics.FirstOrDefault()?.Goals.Assists ?? 0,
                PenaltyGoals = p.Statistics.FirstOrDefault()?.Penalty.Scored ?? 0
            });
        }

        public async Task<Player?> GetPlayerByIdAsync(int playerId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<PlayerResponse>($"players?id={playerId}&season={season}", cancellationToken);
            var p = data.FirstOrDefault();

            if (p == null) return null;

            return new Player
            {
                Id = p.Player.Id,
                Name = p.Player.Name,
                Age = p.Player.Age ?? 0,
                Nationality = p.Player.Nationality,
                Height = p.Player.Height,
                Weight = p.Player.Weight,
                Photo = p.Player.Photo,
                TeamId = p.Statistics.FirstOrDefault()?.Team.Id ?? 0,
                Statistics = p.Statistics.Select(s => new PlayerStatistic
                {
                    TeamId = s.Team.Id ?? 0,
                    TeamName = s.Team.Name,
                    TeamLogo = "",
                    LeagueId = s.League.Id,
                    LeagueName = s.League.Name,
                    Season = s.League.Season?.ToString() ?? season.ToString(),
                    Appearences = s.Games.Appearences ?? 0,
                    Lineups = s.Games.Lineups ?? 0,
                    Minutes = s.Games.Minutes ?? 0,
                    Number = s.Games.Number,
                    Position = s.Games.Position,
                    Rating = s.Games.Rating,
                    Captain = s.Games.Captain ?? false,
                    Goals = s.Goals.Total ?? 0,
                    Conceded = s.Goals.Conceded ?? 0,
                    Assists = s.Goals.Assists ?? 0,
                    Saves = s.Goals.Saves ?? 0,
                    PassesTotal = s.Passes.Total ?? 0,
                    PassesKey = s.Passes.Key ?? 0,
                    PassesAccuracy = s.Passes.Accuracy ?? 0,
                    TacklesTotal = s.Tackles.Total ?? 0,
                    Blocks = s.Tackles.Blocks ?? 0,
                    Interceptions = s.Tackles.Interceptions ?? 0,
                    DuelsTotal = s.Duels.Total ?? 0,
                    DuelsWon = s.Duels.Won ?? 0,
                    DribblesAttempts = s.Dribbles.Attempts ?? 0,
                    DribblesSuccess = s.Dribbles.Success ?? 0,
                    DribblesPast = s.Dribbles.Past ?? 0,
                    FoulsDrawn = s.Fouls.Drawn ?? 0,
                    FoulsCommitted = s.Fouls.Committed ?? 0,
                    YellowCards = s.Cards.Yellow ?? 0,
                    YellowRedCards = s.Cards.Yellowred ?? 0,
                    RedCards = s.Cards.Red ?? 0,
                    PenaltiesWon = s.Penalty.Won ?? 0,
                    PenaltiesCommited = s.Penalty.Commited ?? 0,
                    PenaltiesScored = s.Penalty.Scored ?? 0,
                    PenaltiesMissed = s.Penalty.Missed ?? 0,
                    PenaltiesSaved = s.Penalty.Saved ?? 0
                }).ToList()
            };
        }
        public async Task<IEnumerable<Player>> GetPlayersByTeamAsync(int teamId, int season, CancellationToken cancellationToken = default)
        {
            var players = new List<Player>();
            int page = 1;
            int totalPages = 1;

            do
            {
                var result = await GetEnvelopeAsync<PlayerResponse>($"players?team={teamId}&season={season}&page={page}", cancellationToken);
                totalPages = result.Paging.Total;

                var mappedPlayers = result.Response.Select(p => new Player
                {
                    Id = p.Player.Id,
                    Name = p.Player.Name,
                    Age = p.Player.Age ?? 0,
                    Nationality = p.Player.Nationality,
                    Height = p.Player.Height,
                    Weight = p.Player.Weight,
                    Photo = p.Player.Photo,
                    TeamId = teamId,
                    Statistics = p.Statistics.Select(s => new PlayerStatistic
                    {
                        TeamId = s.Team.Id ?? 0,
                        TeamName = s.Team.Name,
                        TeamLogo = "",
                        LeagueId = s.League.Id,
                        LeagueName = s.League.Name,
                        Season = s.League.Season?.ToString() ?? season.ToString(),
                        Appearences = s.Games.Appearences ?? 0,
                        Lineups = s.Games.Lineups ?? 0,
                        Minutes = s.Games.Minutes ?? 0,
                        Number = s.Games.Number,
                        Position = s.Games.Position,
                        Rating = s.Games.Rating,
                        Captain = s.Games.Captain ?? false,
                        Goals = s.Goals.Total ?? 0,
                        Conceded = s.Goals.Conceded ?? 0,
                        Assists = s.Goals.Assists ?? 0,
                        Saves = s.Goals.Saves ?? 0,
                        PassesTotal = s.Passes.Total ?? 0,
                        PassesKey = s.Passes.Key ?? 0,
                        PassesAccuracy = s.Passes.Accuracy ?? 0,
                        TacklesTotal = s.Tackles.Total ?? 0,
                        Blocks = s.Tackles.Blocks ?? 0,
                        Interceptions = s.Tackles.Interceptions ?? 0,
                        DuelsTotal = s.Duels.Total ?? 0,
                        DuelsWon = s.Duels.Won ?? 0,
                        DribblesAttempts = s.Dribbles.Attempts ?? 0,
                        DribblesSuccess = s.Dribbles.Success ?? 0,
                        DribblesPast = s.Dribbles.Past ?? 0,
                        FoulsDrawn = s.Fouls.Drawn ?? 0,
                        FoulsCommitted = s.Fouls.Committed ?? 0,
                        YellowCards = s.Cards.Yellow ?? 0,
                        YellowRedCards = s.Cards.Yellowred ?? 0,
                        RedCards = s.Cards.Red ?? 0,
                        PenaltiesWon = s.Penalty.Won ?? 0,
                        PenaltiesCommited = s.Penalty.Commited ?? 0,
                        PenaltiesScored = s.Penalty.Scored ?? 0,
                        PenaltiesMissed = s.Penalty.Missed ?? 0,
                        PenaltiesSaved = s.Penalty.Saved ?? 0
                    }).ToList()
                });

                players.AddRange(mappedPlayers);

                page++;
                
                // Avoid 429 errors when there are many pages
                if (page <= totalPages)
                {
                    await Task.Delay(500, cancellationToken);
                }
                
            } while (page <= totalPages);

            return players;
        }

        public async Task<IEnumerable<Coach>> GetCoachesByTeamAsync(int teamId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<CoachApiResponse>($"coachs?team={teamId}", cancellationToken);

            return data.Select(c => new Coach
            {
                Id = c.Id,
                Name = c.Name,
                FirstName = c.FirstName ?? string.Empty,
                LastName = c.LastName ?? string.Empty,
                Age = c.Age ?? 0,
                Nationality = c.Nationality ?? string.Empty,
                Height = c.Height ?? string.Empty,
                Weight = c.Weight ?? string.Empty,
                Photo = c.Photo ?? string.Empty,
                BirthDate = DateTime.TryParse(c.Birth?.Date, out var bd) ? bd : null,
                BirthPlace = c.Birth?.Place ?? string.Empty,
                BirthCountry = c.Birth?.Country ?? string.Empty,
                TeamId = c.Team?.Id ?? teamId,
                Career = c.Career.Select(cr => new CoachCareerEntry
                {
                    TeamId = cr.Team.Id ?? 0,
                    TeamName = cr.Team.Name,
                    TeamLogo = cr.Team.Logo,
                    StartDate = DateTime.TryParse(cr.Start, out var sd) ? sd : null,
                    EndDate = DateTime.TryParse(cr.End, out var ed) ? ed : null
                }).ToList()
            });
        }

        public async Task<IEnumerable<Venue>> GetVenuesAsync(int countryId, CancellationToken cancellationToken = default)
        {
            // The v3 API doesn't directly support venues by countryId easily without mapping,
            // so we typically fetch them via teams. For now, returning empty to prevent errors.
            return await Task.FromResult(new List<Venue>());
        }

        private static string? TryExtractGroup(string? round)
        {
            if (string.IsNullOrWhiteSpace(round)) return null;

            var match = Regex.Match(round, @"\bGroup\s+([A-Za-z0-9]+)\b", RegexOptions.IgnoreCase);
            if (!match.Success) return null;

            return match.Groups[1].Value.ToUpperInvariant();
        }

        private static Fixture MapFixture(FixtureResponse f)
        {
            var round = f.League.Round ?? string.Empty;

            return new Fixture
            {
                Id = f.Fixture.Id,
                LeagueId = f.League.Id,
                Season = f.League.Season,
                Round = round,
                Group = TryExtractGroup(round),
                Date = f.Fixture.Date,
                Status = f.Fixture.Status.Short,
                Elapsed = f.Fixture.Status.Elapsed ?? 0,
                HomeTeamId = f.Teams.Home.Id ?? 0,
                AwayTeamId = f.Teams.Away.Id ?? 0,
                HomeScore = f.Goals.Home,
                AwayScore = f.Goals.Away,
                VenueId = f.Fixture.Venue.Id,
                VenueName = f.Fixture.Venue.Name ?? string.Empty,
                VenueCity = f.Fixture.Venue.City ?? string.Empty,
                Referee = f.Fixture.Referee
            };
        }

        public async Task<IEnumerable<Fixture>> GetFixturesByDateAsync(DateTime date, CancellationToken cancellationToken = default)
        {
            var dateStr = date.ToString("yyyy-MM-dd");
            var data = await GetAsync<FixtureResponse>($"fixtures?date={dateStr}", cancellationToken);
            
            return data.Select(MapFixture);
        }

        public async Task<IEnumerable<Fixture>> GetFixturesByLeagueAsync(int leagueId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<FixtureResponse>($"fixtures?league={leagueId}&season={season}", cancellationToken);
            
            return data.Select(MapFixture);
        }

        public async Task<IEnumerable<Fixture>> GetLiveFixturesAsync(CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<FixtureResponse>("fixtures?live=all", cancellationToken);
            
            return data.Select(MapFixture);
        }

        public async Task<Fixture?> GetFixtureByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<FixtureResponse>($"fixtures?id={id}", cancellationToken);
            var f = data.FirstOrDefault();
            
            if (f == null) return null;

            return MapFixture(f);
        }

        public async Task<MatchDetails?> GetMatchDetailsAsync(int fixtureId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<MatchDetailsResponse>($"fixtures?id={fixtureId}", cancellationToken);
            var matchData = data.FirstOrDefault();
            
            if (matchData == null) return null;

            // Use the events/lineups/statistics in the fixtures?id=X response instead of calling 3 separate APIs
            // (MatchDetailsResponse already includes Events, Lineups and Statistics)
            // → Saves 3 API calls per fixture (75% less API usage for match details)
            var events = matchData.Events;
            var lineups = matchData.Lineups;
            var statistics = matchData.Statistics;

            var details = new MatchDetails
            {
                FixtureId = fixtureId,
                Score = new MatchScore
                {
                    Halftime = new TeamScore { Home = matchData.Score?.Halftime?.Home, Away = matchData.Score?.Halftime?.Away },
                    Fulltime = new TeamScore { Home = matchData.Score?.Fulltime?.Home, Away = matchData.Score?.Fulltime?.Away },
                    ExtraTime = new TeamScore { Home = matchData.Score?.Extratime?.Home, Away = matchData.Score?.Extratime?.Away },
                    Penalty = new TeamScore { Home = matchData.Score?.Penalty?.Home, Away = matchData.Score?.Penalty?.Away }
                },
                Events = events.Select(e => new MatchEvent
                {
                    Time = e.Time.Elapsed,
                    ExtraTime = e.Time.Extra,
                    TeamId = e.Team.Id ?? 0,
                    PlayerId = e.Player.Id ?? 0,
                    PlayerName = e.Player.Name,
                    AssistId = e.Assist.Id,
                    AssistName = e.Assist.Name,
                    Type = e.Type,
                    Detail = e.Detail,
                    Comments = e.Comments
                }).ToList(),
                Statistics = statistics.SelectMany(s => s.Statistics.Select(stat => new MatchStatistic
                {
                    TeamId = s.Team.Id ?? 0,
                    Type = stat.Type,
                    Value = stat.Value?.ToString() ?? "0"
                })).ToList()
            };

            if (lineups.Count >= 2)
            {
                details.Lineups = new MatchLineups
                {
                    Home = MapTeamLineup(lineups[0]),
                    Away = MapTeamLineup(lineups[1])
                };
            }

            return details;
        }

        private TeamLineup MapTeamLineup(LineupInfo lineup)
        {
            return new TeamLineup
            {
                TeamId = lineup.Team.Id ?? 0,
                Formation = lineup.Formation,
                CoachId = lineup.Coach?.Id ?? 0,
                CoachName = lineup.Coach?.Name ?? string.Empty,
                StartingXI = lineup.StartXI.Select(p => new LineupPlayer
                {
                    PlayerId = p.Player.Id ?? 0,
                    Name = p.Player.Name,
                    Number = p.Player.Number ?? 0,
                    Position = p.Player.Position
                }).ToList(),
                Substitutes = lineup.Substitutes.Select(p => new LineupPlayer
                {
                    PlayerId = p.Player.Id ?? 0,
                    Name = p.Player.Name,
                    Number = p.Player.Number ?? 0,
                    Position = p.Player.Position
                }).ToList()
            };
        }

        public async Task<Standing?> GetStandingsAsync(int leagueId, int season, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<StandingResponse>($"standings?league={leagueId}&season={season}", cancellationToken);
            var standingData = data.FirstOrDefault();

            if (standingData == null || standingData.League.Standings.Count == 0) return null;

            var rankings = standingData.League.Standings.SelectMany(group => group).Where(r => r.Team.Id.HasValue).ToList();
            if (rankings.Count == 0) return null;

            return new Standing
            {
                Id = $"{leagueId}_{season}",
                LeagueId = leagueId,
                Season = season,
                Rankings = rankings.Select(r => new StandingRank
                {
                    Rank = r.Rank ?? 0,
                    TeamId = r.Team.Id ?? 0,
                    TeamName = r.Team.Name,
                    Points = r.Points ?? 0,
                    GoalsDiff = r.GoalsDiff ?? 0,
                    Group = r.Group,
                    Form = r.Form,
                    Status = r.Status,
                    Description = r.Description,
                    Update = r.Update,
                    All = MapStandingRecord(r.All),
                    Home = MapStandingRecord(r.Home),
                    Away = MapStandingRecord(r.Away)
                }).ToList()
            };
        }

        public async Task<IEnumerable<InjuryReport>> GetInjuriesByLeagueAsync(int leagueId, int season, DateTime date, CancellationToken cancellationToken = default)
        {
            var dateStr = date.ToString("yyyy-MM-dd");
            var data = await GetAsync<InjuryResponse>($"injuries?league={leagueId}&season={season}&date={dateStr}", cancellationToken);

            return data
                .Where(x => x.Player.Id.HasValue && x.Team.Id.HasValue && x.Fixture.Id.HasValue)
                .Select(x => new InjuryReport
            {
                PlayerId = x.Player.Id ?? 0,
                PlayerName = x.Player.Name,
                TeamId = x.Team.Id ?? 0,
                TeamName = x.Team.Name,
                FixtureId = x.Fixture.Id,
                FixtureDate = x.Fixture.Date,
                Type = x.Type,
                Reason = x.Reason
            });
        }

        private StandingRecord MapStandingRecord(StandingRecordInfo record)
        {
            if (record == null) return new StandingRecord();

            return new StandingRecord
            {
                Played = record.Played ?? 0,
                Win = record.Win ?? 0,
                Draw = record.Draw ?? 0,
                Lose = record.Lose ?? 0,
                Goals = new StandingGoals
                {
                    For = record.Goals?.For ?? 0,
                    Against = record.Goals?.Against ?? 0
                }
            };
        }
        public async Task<MatchPrediction?> GetPredictionAsync(int fixtureId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<PredictionResponse>($"predictions?fixture={fixtureId}", cancellationToken);
            var predictionData = data.FirstOrDefault();

            if (predictionData == null) return null;

            var detail = predictionData.Predictions;
            return new MatchPrediction
            {
                FixtureId = fixtureId,
                WinOrDraw = detail.WinOrDraw,
                UnderOver = detail.UnderOver,
                Advice = detail.Advice,
                Winner = new PredictionWinner
                {
                    Id = detail.Winner.Id,
                    Name = detail.Winner.Name,
                    Comment = detail.Winner.Comment
                },
                Goals = new PredictionGoals
                {
                    Home = detail.Goals.Home,
                    Away = detail.Goals.Away
                },
                Percent = new PredictionPercent
                {
                    Home = detail.Percent.Home,
                    Draw = detail.Percent.Draw,
                    Away = detail.Percent.Away
                }
            };
        }

        public async Task<PredictionFullDto?> GetPredictionFullAsync(int fixtureId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<PredictionFullResponse>($"predictions?fixture={fixtureId}", cancellationToken);
            var predictionData = data.FirstOrDefault();

            if (predictionData == null) return null;

            var detail = predictionData.Predictions;
            var mappedPrediction = new MatchPrediction
            {
                FixtureId = fixtureId,
                WinOrDraw = detail.WinOrDraw,
                UnderOver = detail.UnderOver,
                Advice = detail.Advice,
                Winner = new PredictionWinner
                {
                    Id = detail.Winner.Id,
                    Name = detail.Winner.Name,
                    Comment = detail.Winner.Comment
                },
                Goals = new PredictionGoals
                {
                    Home = detail.Goals.Home,
                    Away = detail.Goals.Away
                },
                Percent = new PredictionPercent
                {
                    Home = detail.Percent.Home,
                    Draw = detail.Percent.Draw,
                    Away = detail.Percent.Away
                }
            };

            var comparison = predictionData.Comparison;
            var teams = predictionData.Teams;
            var league = predictionData.League;

            return new PredictionFullDto
            {
                FixtureId = fixtureId,
                Predictions = mappedPrediction,
                Comparison = new PredictionComparisonDto
                {
                    Form = new ComparisonMetricDto { Home = comparison.Form.Home, Away = comparison.Form.Away },
                    Att = new ComparisonMetricDto { Home = comparison.Att.Home, Away = comparison.Att.Away },
                    Def = new ComparisonMetricDto { Home = comparison.Def.Home, Away = comparison.Def.Away },
                    Goals = new ComparisonMetricDto { Home = comparison.Goals.Home, Away = comparison.Goals.Away },
                    H2H = new ComparisonMetricDto { Home = comparison.H2H.Home, Away = comparison.H2H.Away },
                    Total = new ComparisonMetricDto { Home = comparison.Total.Home, Away = comparison.Total.Away },
                    PoissonDistribution = new PoissonDistributionDto
                    {
                        Home = ParsePoissonDistributionElement(comparison.PoissonDistribution.Home),
                        Away = ParsePoissonDistributionElement(comparison.PoissonDistribution.Away)
                    }
                },
                Teams = new PredictionTeamsDto
                {
                    Home = new PredictionTeamSnapshotDto
                    {
                        Id = teams.Home.Id ?? 0,
                        Name = teams.Home.Name,
                        Logo = teams.Home.Logo,
                        LeagueForm = string.IsNullOrWhiteSpace(teams.Home.League.Form) ? null : teams.Home.League.Form,
                        Last5 = new PredictionTeamLast5Dto
                        {
                            Played = teams.Home.Last5.Played,
                            Form = string.IsNullOrWhiteSpace(teams.Home.Last5.Form) ? null : teams.Home.Last5.Form,
                            Att = string.IsNullOrWhiteSpace(teams.Home.Last5.Att) ? null : teams.Home.Last5.Att,
                            Def = string.IsNullOrWhiteSpace(teams.Home.Last5.Def) ? null : teams.Home.Last5.Def,
                            Goals = new Last5GoalsDto
                            {
                                For = new Last5GoalsSideDto
                                {
                                    Total = teams.Home.Last5.Goals.For.Total,
                                    Average = string.IsNullOrWhiteSpace(teams.Home.Last5.Goals.For.Average) ? null : teams.Home.Last5.Goals.For.Average
                                },
                                Against = new Last5GoalsSideDto
                                {
                                    Total = teams.Home.Last5.Goals.Against.Total,
                                    Average = string.IsNullOrWhiteSpace(teams.Home.Last5.Goals.Against.Average) ? null : teams.Home.Last5.Goals.Against.Average
                                }
                            }
                        }
                    },
                    Away = new PredictionTeamSnapshotDto
                    {
                        Id = teams.Away.Id ?? 0,
                        Name = teams.Away.Name,
                        Logo = teams.Away.Logo,
                        LeagueForm = string.IsNullOrWhiteSpace(teams.Away.League.Form) ? null : teams.Away.League.Form,
                        Last5 = new PredictionTeamLast5Dto
                        {
                            Played = teams.Away.Last5.Played,
                            Form = string.IsNullOrWhiteSpace(teams.Away.Last5.Form) ? null : teams.Away.Last5.Form,
                            Att = string.IsNullOrWhiteSpace(teams.Away.Last5.Att) ? null : teams.Away.Last5.Att,
                            Def = string.IsNullOrWhiteSpace(teams.Away.Last5.Def) ? null : teams.Away.Last5.Def,
                            Goals = new Last5GoalsDto
                            {
                                For = new Last5GoalsSideDto
                                {
                                    Total = teams.Away.Last5.Goals.For.Total,
                                    Average = string.IsNullOrWhiteSpace(teams.Away.Last5.Goals.For.Average) ? null : teams.Away.Last5.Goals.For.Average
                                },
                                Against = new Last5GoalsSideDto
                                {
                                    Total = teams.Away.Last5.Goals.Against.Total,
                                    Average = string.IsNullOrWhiteSpace(teams.Away.Last5.Goals.Against.Average) ? null : teams.Away.Last5.Goals.Against.Average
                                }
                            }
                        }
                    }
                },
                League = new PredictionLeagueDto
                {
                    Id = league.Id ?? 0,
                    Name = league.Name,
                    Logo = league.Logo,
                    Country = league.Country,
                    Flag = league.Flag,
                    Season = league.Season
                },
                H2H = predictionData.H2H.Select(x => new PredictionH2HFixtureDto
                {
                    FixtureId = x.Fixture.Id ?? 0,
                    DateUtc = x.Fixture.Date,
                    LeagueId = x.League.Id ?? 0,
                    LeagueName = x.League.Name,
                    Season = x.League.Season,
                    HomeTeamName = x.Teams.Home.Name,
                    AwayTeamName = x.Teams.Away.Name,
                    HalftimeHome = x.Score.Halftime.Home,
                    HalftimeAway = x.Score.Halftime.Away,
                    FulltimeHome = x.Score.Fulltime.Home,
                    FulltimeAway = x.Score.Fulltime.Away
                }).ToList()
            };
        }

        private static Dictionary<string, string> ParsePoissonDistributionElement(System.Text.Json.JsonElement element)
        {
            if (element.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var dict = new Dictionary<string, string>();
                foreach (var prop in element.EnumerateObject())
                {
                    if (prop.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        dict[prop.Name] = prop.Value.GetString() ?? string.Empty;
                    }
                    else if (prop.Value.ValueKind == System.Text.Json.JsonValueKind.Number)
                    {
                        dict[prop.Name] = prop.Value.GetDouble().ToString(CultureInfo.InvariantCulture);
                    }
                }
                return dict;
            }

            return new Dictionary<string, string>();
        }

        public async Task<MatchOdds?> GetOddsAsync(int fixtureId, CancellationToken cancellationToken = default)
        {
            var data = await GetAsync<OddsResponse>($"odds?fixture={fixtureId}", cancellationToken);
            var oddsData = data.FirstOrDefault();

            if (oddsData == null) return null;

            return new MatchOdds
            {
                FixtureId = fixtureId,
                Update = oddsData.Update,
                Bookmakers = oddsData.Bookmakers
                    .Where(b => b.Id.HasValue)
                    .Select(b => new Bookmaker
                    {
                        Id = b.Id ?? 0,
                        Name = b.Name,
                        Bets = b.Bets
                            .Where(bet => bet.Id.HasValue)
                            .Select(bet => new Bet
                            {
                                Id = bet.Id ?? 0,
                                Name = bet.Name,
                                Values = bet.Values.Select(v => new BetValue
                                {
                                    Value = v.Value?.ToString() ?? "",
                                    Odd = v.Odd
                                }).ToList()
                            }).ToList()
                    }).ToList()
            };
        }

        public async Task<MatchH2H?> GetH2HAsync(string h2hId, CancellationToken cancellationToken = default)
        {
            // h2hId is typically formatted as "team1Id-team2Id"
            var data = await GetAsync<FixtureResponse>($"fixtures/headtohead?h2h={h2hId}", cancellationToken);

            var fixtures = data.Select(MapFixture).ToList();

            return new MatchH2H
            {
                Id = h2hId,
                Fixtures = fixtures
            };
        }
    }
}
