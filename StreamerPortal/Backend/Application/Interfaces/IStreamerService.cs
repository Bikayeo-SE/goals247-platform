using System.Threading.Tasks;
using Application.Models;
using System;
using System.Collections.Generic;

namespace Application.Interfaces
{
    public interface IStreamerService
    {
        Task<CreateLiveStreamResult> CreateLiveStreamAsync(string userId, string title, int? fixtureId = null, string? thumbnailBase64 = null);
        Task<object> GetMySessionsAsync(string userId);
        Task<object> GetMyProfileAsync(string userId);
        Task<object> UpdateMyProfileAsync(string userId, string name, string nickname, DateTime birthdayUtc, string email);
        Task<bool> UpdateSessionThumbnailAsync(string userId, string sessionId, byte[] thumbnailData, string contentType);
        Task<List<object>> GetUpcomingFixturesAsync();
    }
}
