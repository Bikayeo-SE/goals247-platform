using Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    public interface IStreamerHourlyRateRepository
    {
        Task CreateAsync(StreamerHourlyRate rate);
        Task<bool> ExistsByEffectiveFromAsync(string streamerId, DateTime effectiveFromUtc);
        Task<IReadOnlyList<StreamerHourlyRate>> GetByStreamerAsync(string streamerId, int limit);
        Task<IReadOnlyList<StreamerHourlyRate>> GetByStreamersUpToAsync(IReadOnlyList<string> streamerIds, DateTime toUtc);
    }
}

