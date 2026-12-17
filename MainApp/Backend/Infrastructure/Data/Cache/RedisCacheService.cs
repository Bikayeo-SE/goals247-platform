using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using StackExchange.Redis;

namespace MainApp.Infrastructure.Data.Cache
{
    public class RedisCacheService : IRedisCacheService
    {
        private readonly IConnectionMultiplexer _redis;
        private readonly IDatabase _db;

        public RedisCacheService(IConnectionMultiplexer redis)
        {
            _redis = redis;
            _db = _redis.GetDatabase();
        }

        public async Task<string?> GetStringAsync(string key)
        {
            return await _db.StringGetAsync(key);
        }

        public async Task<long> GetLongAsync(string key)
        {
            var value = await _db.StringGetAsync(key);
            if (!value.HasValue) return 0;
            return long.TryParse(value.ToString(), out var parsed) ? parsed : 0;
        }

        public async Task<IDictionary<string, string?>> GetStringsAsync(IEnumerable<string> keys)
        {
            var keyList = keys.ToList();
            if (keyList.Count == 0)
                return new Dictionary<string, string?>();

            var redisKeys = keyList.Select(k => (RedisKey)k).ToArray();
            var values = await _db.StringGetAsync(redisKeys);

            var result = new Dictionary<string, string?>(keyList.Count);
            for (int i = 0; i < keyList.Count; i++)
            {
                result[keyList[i]] = values[i].HasValue ? (string?)values[i] : null;
            }
            return result;
        }

        public async Task<IEnumerable<string>> GetKeysByPatternAsync(string pattern)
        {
            var server = _redis.GetServer(_redis.GetEndPoints().First());
            var keys = new List<string>();
            await foreach (var key in server.KeysAsync(pattern: pattern))
            {
                keys.Add(key.ToString());
            }
            return keys;
        }

        public async Task<IReadOnlyCollection<string>> GetSetMembersAsync(string key)
        {
            var values = await _db.SetMembersAsync(key);
            if (values.Length == 0) return Array.Empty<string>();
            return values.Where(v => v.HasValue).Select(v => (string)v!).ToArray();
        }

        public async Task AddToSetAsync(string key, IEnumerable<string> members, TimeSpan? expiry = null)
        {
            var arr = members?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray() ?? Array.Empty<string>();
            if (arr.Length == 0) return;

            var values = arr.Select(x => (RedisValue)x).ToArray();
            await _db.SetAddAsync(key, values);
            if (expiry.HasValue) await _db.KeyExpireAsync(key, expiry);
        }

        public async Task RemoveFromSetAsync(string key, IEnumerable<string> members)
        {
            var arr = members?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray() ?? Array.Empty<string>();
            if (arr.Length == 0) return;

            var values = arr.Select(x => (RedisValue)x).ToArray();
            await _db.SetRemoveAsync(key, values);
        }

        public async Task<long> IncrementAsync(string key, long value = 1, TimeSpan? expiry = null)
        {
            var result = await _db.StringIncrementAsync(key, value);
            if (expiry.HasValue) await _db.KeyExpireAsync(key, expiry);
            return result;
        }

        public async Task SetStringAsync(string key, string value, TimeSpan? expiry = null)
        {
            await _db.StringSetAsync(key, value, expiry);
        }

        public async Task RemoveAsync(string key)
        {
            await _db.KeyDeleteAsync(key);
        }
    }
}
