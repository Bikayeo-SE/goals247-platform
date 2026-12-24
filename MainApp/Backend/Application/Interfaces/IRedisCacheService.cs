using System.Collections.Generic;
using System.Threading.Tasks;

namespace MainApp.Application.Interfaces
{
    public interface IRedisCacheService
    {
        Task<string?> GetStringAsync(string key);
        Task<long> GetLongAsync(string key);
        Task<IDictionary<string, string?>> GetStringsAsync(IEnumerable<string> keys);
        Task<IEnumerable<string>> GetKeysByPatternAsync(string pattern);
        Task<IReadOnlyCollection<string>> GetSetMembersAsync(string key);
        Task AddToSetAsync(string key, IEnumerable<string> members, System.TimeSpan? expiry = null);
        Task RemoveFromSetAsync(string key, IEnumerable<string> members);
        Task<long> IncrementAsync(string key, long value = 1, System.TimeSpan? expiry = null);
        Task SetStringAsync(string key, string value, System.TimeSpan? expiry = null);
        Task RemoveAsync(string key);
    }
}
