using System.Collections.Generic;
using System.Threading.Tasks;
using MainApp.Domain.Entities;
using System;

namespace MainApp.Application.Interfaces
{
    public interface ITeamRepository
    {
        Task<IEnumerable<Team>> GetAllAsync();
        Task<Team> GetByIdAsync(int id);
        Task<IEnumerable<Team>> GetByIdsAsync(IEnumerable<int> ids);
        Task UpsertAsync(Team team);
    }

    public interface ICountryRepository
    {
        Task<IEnumerable<Country>> GetAllAsync();
        Task<Country> GetByIdAsync(string code);
        Task UpsertAsync(Country country);
    }

    public interface IVenueRepository
    {
        Task<Venue> GetByIdAsync(int id);
        Task<IEnumerable<Venue>> GetByIdsAsync(IEnumerable<int> ids);
        Task UpsertAsync(Venue venue);
    }

    public interface IPlayerRepository
    {
        Task<IEnumerable<Player>> GetAllAsync();
        Task<IEnumerable<Player>> GetTopAsync(int limit);
        Task<Player> GetByIdAsync(int id);
        Task<IEnumerable<Player>> GetByTeamIdAsync(int teamId);
        Task<IEnumerable<Player>> SearchAsync(string query);
        Task UpsertAsync(Player player);
    }

    public interface IFixtureRepository
    {
        Task<IEnumerable<Fixture>> GetAllAsync();
        Task<IEnumerable<Fixture>> GetByDateAsync(DateTime date);
        Task<IEnumerable<Fixture>> GetByDateFilteredAsync(DateTime date, int? leagueId, int? teamId);
        Task<IEnumerable<Fixture>> GetByDateRangeAsync(DateTime start, DateTime end);
        Task<IEnumerable<Fixture>> GetByDateRangeFilteredAsync(DateTime start, DateTime end, int? leagueId, int? teamId);
        Task<IEnumerable<Fixture>> GetByLeagueSeasonAndDateRangeAsync(int leagueId, int season, DateTime start, DateTime end);
        Task<IEnumerable<Fixture>> GetByLeagueAndSeasonAsync(int leagueId, int season);
        Task<long> CountFinishedByLeagueAndSeasonAsync(int leagueId, int season);
        Task<DateTime?> GetEarliestFixtureDateUtcByLeagueAndSeasonAsync(int leagueId, int season);
        Task<Fixture?> GetLatestFinishedByRoundRegexAsync(int leagueId, int season, string includeRegex, string? excludeRegex = null);
        Task<IEnumerable<Fixture>> GetRecentByTeamIdAsync(int teamId, int limit = 10, int? season = null, int? leagueId = null);
        Task<IEnumerable<Fixture>> GetH2HByTeamsAsync(int teamId1, int teamId2, int limit = 20, bool onlyFinished = true);
        Task<Fixture> GetByIdAsync(int id);
        Task<IEnumerable<int>> GetTeamIdsByLeaguesAndSeasonsAsync(IEnumerable<int> leagueIds, int startYear, int endYear);
        Task<IEnumerable<int>> GetTeamIdsByLeagueAsync(int leagueId, int? season);
        Task<IEnumerable<int>> GetDistinctLeagueIdsAsync();
        Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds);
        Task UpsertAsync(Fixture fixture);
    }

    public interface IMatchDetailsRepository
    {
        Task<MatchDetails> GetByFixtureIdAsync(int fixtureId);
        Task<IEnumerable<MatchDetails>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds);
        Task UpsertAsync(MatchDetails details);
    }

    public interface IStandingRepository
    {
        Task<Standing> GetByLeagueAndSeasonAsync(int leagueId, int season);
        Task<IEnumerable<int>> GetDistinctLeagueIdsAsync();
        Task<IEnumerable<int>> GetDistinctSeasonsByLeagueIdAsync(int leagueId);
        Task<IDictionary<int, IEnumerable<int>>> GetDistinctSeasonsByLeagueIdsAsync(IEnumerable<int> leagueIds);
        Task<IEnumerable<Standing>> GetByTeamIdAsync(int teamId);
        Task UpsertAsync(Standing standing);
    }

    public interface IMatchPredictionRepository
    {
        Task<MatchPrediction> GetByFixtureIdAsync(int fixtureId);
        Task<IEnumerable<MatchPrediction>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds);
        Task UpsertAsync(MatchPrediction prediction);
    }

    public interface IMatchOddsRepository
    {
        Task<MatchOdds> GetByFixtureIdAsync(int fixtureId);
        Task<IEnumerable<MatchOdds>> GetByFixtureIdsAsync(IEnumerable<int> fixtureIds);
        Task UpsertAsync(MatchOdds odds);
    }

    public interface IMatchH2HRepository
    {
        Task<MatchH2H> GetByIdAsync(string id);
        Task UpsertAsync(MatchH2H h2h);
    }

    public interface ITopScorerRepository
    {
        Task<TopScorer> GetByLeagueAndSeasonAsync(int leagueId, int season);
        Task UpsertAsync(TopScorer topScorer);
    }

    public interface ICoachRepository
    {
        Task<Coach> GetByIdAsync(int id);
        Task<IEnumerable<Coach>> GetByTeamIdAsync(int teamId);
        Task<IEnumerable<Coach>> GetAllAsync();
        Task UpsertAsync(Coach coach);
    }

    public interface IWorldCupDigestItemRepository
    {
        Task<WorldCupDigestItem?> GetByIdAsync(string id);
        Task<IEnumerable<WorldCupDigestItem>> GetLatestAsync(int leagueId, int season, int limit, DateTime? before = null);
        Task<long> DeleteOlderThanAsync(int leagueId, int season, DateTime cutoffUtc);
        Task UpsertAsync(WorldCupDigestItem item);
    }

    public interface INewsArticleRepository
    {
        Task<NewsArticle?> GetByIdAsync(string id);
        Task<IEnumerable<NewsArticle>> GetLatestDoneAsync(int limit, DateTime? before = null);
        Task<IEnumerable<NewsArticle>> GetLatestDoneByTagAsync(string tag, int limit, DateTime? before = null);
        Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAsync(string language, int limit, DateTime? before = null);
        Task<IEnumerable<NewsArticle>> GetLatestDoneByLanguageAndTagAsync(string language, string tag, int limit, DateTime? before = null);
        Task<IEnumerable<NewsArticle>> GetLatestByLanguageAndStatusAsync(string language, string status, int limit, DateTime? before = null);
        Task<IEnumerable<NewsArticle>> GetLatestByLanguageTagAndStatusAsync(string language, string tag, string status, int limit, DateTime? before = null);
        Task<IEnumerable<string>> GetTopTagsDoneAsync(int limit, IEnumerable<string> exclude);
        Task<IEnumerable<string>> GetTopTagsDoneByLanguageAsync(string language, int limit, IEnumerable<string> exclude);
        Task<IEnumerable<NewsArticle>> GetNewForDetailAsync(int limit, int maxAttemptCount);
        Task UpsertOverviewAsync(NewsArticle article);
        Task MarkDoneAsync(string id, string contentText, IEnumerable<string> contentImages, IEnumerable<NewsContentBlock> contentBlocks, string? imageUrl, DateTime fetchedAtUtc);
        Task IncrementDetailAttemptAsync(string id, string reason, DateTime updatedAtUtc);
        Task MarkDetailFailedAsync(string id, string reason, DateTime failedAtUtc);
    }

    public interface ILiveRoomRepository
    {
        Task<LiveRoom> GetByIdAsync(string id);
        Task<IEnumerable<LiveRoom>> GetAllAsync();
        Task UpsertAsync(LiveRoom liveRoom);
    }

    public interface IViewerUserRepository
    {
        Task<ViewerUser?> GetByIdAsync(string id);
        Task<ViewerUser?> GetByNormalizedUsernameAsync(string normalizedUsername);
        Task CreateAsync(ViewerUser user);
        Task<IEnumerable<ViewerUser>> GetInactiveEligibleForActivationAsync(DateTime cutoffUtc, int limit);
        Task SetActiveAsync(IEnumerable<string> userIds, DateTime activatedAtUtc);
    }

    public interface ILiveRoomCommentRepository
    {
        Task InsertAsync(LiveRoomComment comment);
        Task<IEnumerable<LiveRoomComment>> GetLatestByRoomAsync(string roomId, int limit, DateTime? beforeUtc = null);
    }

    public interface IAppSettingRepository
    {
        Task<int?> GetIntAsync(string key);
        Task SetIntAsync(string key, int value, DateTime updatedAtUtc);
    }
}
