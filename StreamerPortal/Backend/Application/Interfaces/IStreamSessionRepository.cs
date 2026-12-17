using Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    public interface IStreamSessionRepository
    {
        Task CreateAsync(StreamSession session);
        Task<bool> ExistsByTitleNormalizedAsync(string streamerId, string titleNormalized);
        Task<IReadOnlyList<StreamSession>> GetByStreamerAsync(string streamerId, int limit);
        Task<StreamSession?> GetByStreamNameAsync(string streamName);
        Task<StreamSession?> GetByIdAsync(string id);
        Task UpdateAsync(StreamSession session);
        Task<bool> TryMarkLiveAsync(string streamName, DateTime startUtc);
        Task<bool> TryMarkEndAsync(string streamName, DateTime endUtc);
        Task<IReadOnlyList<StreamSession>> GetByStatusAsync(string status, int limit, string? nicknameNormalized);
        Task<IReadOnlyList<StreamSession>> GetOverlappingRangeAsync(DateTime fromUtc, DateTime toUtc, int limit);
        Task<IReadOnlyList<StreamSession>> GetOverlappingRangeByStreamerAsync(string streamerId, DateTime fromUtc, DateTime toUtc, int limit);
    }
}
