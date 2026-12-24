using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace MainApp.Infrastructure.Data
{
    public class MongoRepository<T> where T : class
    {
        protected readonly IMongoCollection<T> _collection;

        public MongoRepository(IMongoDatabase database, string collectionName)
        {
            _collection = database.GetCollection<T>(collectionName);
        }

        public async Task<IEnumerable<T>> GetAllAsync()
        {
            return await _collection.Find(_ => true).ToListAsync();
        }

        public async Task<T> GetByIdAsync(object id)
        {
            var filter = Builders<T>.Filter.Eq("_id", id);
            return await _collection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<IEnumerable<T>> GetByIdsAsync(System.Collections.Generic.IEnumerable<object> ids)
        {
            var filter = Builders<T>.Filter.In("_id", ids);
            return await _collection.Find(filter).ToListAsync();
        }

        public async Task UpsertAsync(object id, T entity)
        {
            var filter = Builders<T>.Filter.Eq("_id", id);
            var options = new ReplaceOptions { IsUpsert = true };
            await _collection.ReplaceOneAsync(filter, entity, options);
        }
    }
}
