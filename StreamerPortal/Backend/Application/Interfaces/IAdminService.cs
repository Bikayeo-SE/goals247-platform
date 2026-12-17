using Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    public interface IAdminService
    {
        Task<IEnumerable<User>> GetStreamersAsync();
        Task<IReadOnlyList<User>> GetUsersAsync();
        Task<User?> CreateStreamerAsync(string username, string password);
        Task<User?> UpdateUserProfileAsync(string id, string name, string nickname, DateTime birthdayUtc, string email);
        Task<bool> DeleteStreamerAsync(string id);
        Task<IReadOnlyList<StreamSession>> GetSessionsAsync(string status, int limit, string? nicknameNormalized);
        Task<object> GetLiveHoursOverviewAsync(DateTime fromUtc, DateTime toUtc);
        Task<object?> GetLiveHoursDetailAsync(string streamerId, DateTime fromUtc, DateTime toUtc);
        Task<object?> GetStreamerRatesAsync(string streamerId, int limit);
        Task<object?> AddStreamerRateAsync(string streamerId, decimal ratePerHour, DateTime effectiveFromUtc);
        Task<object> GetTrackingDataAsync(int days);
    }

    public sealed class AdminTrackingHealthStatus
    {
        public bool IsHealthy { get; set; }
        public string State { get; set; } = "unknown";
        public string MessageKey { get; set; } = "admin.tracking_status_unknown";
        public DateTime? LastAttemptUtc { get; set; }
        public DateTime? LastSuccessUtc { get; set; }
        public int ConsecutiveFailures { get; set; }
    }
}
