using Domain.Entities;

namespace Application.Interfaces
{
    public interface ITrackingEventRepository
    {
        Task CreateAsync(TrackingEvent trackingEvent);
        Task<long> CountAsync(DateTime fromUtc, DateTime toUtc, string? eventType = null);
        Task<long> CountUniqueVisitorsAsync(DateTime fromUtc, DateTime toUtc, bool authenticatedOnly = false);
        Task<long> CountUniqueSessionsAsync(DateTime fromUtc, DateTime toUtc);
        Task<long> CountOnlineVisitorsAsync(DateTime sinceUtc);
        Task<IReadOnlyList<TrackingTopPageRow>> GetTopPagesAsync(DateTime fromUtc, DateTime toUtc, int limit);
        Task<IReadOnlyList<TrackingCountryRow>> GetCountriesAsync(DateTime fromUtc, DateTime toUtc, int limit);
        Task<IReadOnlyList<TrackingEventTypeCountRow>> GetEventTypeCountsAsync(DateTime fromUtc, DateTime toUtc, int limit);
        Task<IReadOnlyList<TrackingDailySummaryRow>> GetDailySummariesAsync(DateTime fromUtc, DateTime toUtc);
        Task<IReadOnlyList<TrackingRecentEventRow>> GetRecentEventsAsync(DateTime fromUtc, DateTime toUtc, int limit);
    }

    public sealed class TrackingTopPageRow
    {
        public string Path { get; set; } = string.Empty;
        public long Views { get; set; }
        public long UniqueVisitors { get; set; }
        public DateTime LastSeenUtc { get; set; }
    }

    public sealed class TrackingCountryRow
    {
        public string CountryCode { get; set; } = string.Empty;
        public string CountryName { get; set; } = string.Empty;
        public long Events { get; set; }
        public long UniqueVisitors { get; set; }
        public DateTime LastSeenUtc { get; set; }
    }

    public sealed class TrackingEventTypeCountRow
    {
        public string EventType { get; set; } = string.Empty;
        public long Count { get; set; }
    }

    public sealed class TrackingDailySummaryRow
    {
        public DateTime DayUtc { get; set; }
        public long PageViews { get; set; }
        public long Sessions { get; set; }
        public long UniqueVisitors { get; set; }
    }

    public sealed class TrackingRecentEventRow
    {
        public string EventType { get; set; } = string.Empty;
        public string? Path { get; set; }
        public string? UserRole { get; set; }
        public string? Username { get; set; }
        public string? CountryCode { get; set; }
        public string? CountryName { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
