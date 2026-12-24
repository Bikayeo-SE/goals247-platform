using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Data;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Infrastructure.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly MongoDbContext _context;

        public UserRepository(MongoDbContext context)
        {
            _context = context;
        }

        public async Task<User?> GetByIdAsync(string id)
        {
            return await _context.Users.Find(u => u.Id == id).FirstOrDefaultAsync();
        }

        public async Task<User?> GetByUsernameAsync(string username)
        {
            return await _context.Users.Find(u => u.Username == username).FirstOrDefaultAsync();
        }

        public async Task<User?> GetByNicknameNormalizedAsync(string nicknameNormalized)
        {
            return await _context.Users.Find(u => u.NicknameNormalized == nicknameNormalized).FirstOrDefaultAsync();
        }

        public async Task<IReadOnlyList<User>> GetAllAsync()
        {
            return await _context.Users.Find(_ => true).ToListAsync();
        }

        public async Task<IEnumerable<User>> GetStreamersAsync()
        {
            return await _context.Users.Find(u => u.Role == "Streamer").ToListAsync();
        }

        public async Task CreateAsync(User user)
        {
            await _context.Users.InsertOneAsync(user);
        }

        public async Task UpdateCredentialsAsync(string username, string passwordHash, string role)
        {
            var update = Builders<User>.Update
                .Set(u => u.PasswordHash, passwordHash)
                .Set(u => u.Role, role);

            await _context.Users.UpdateOneAsync(u => u.Username == username, update);
        }

        public async Task UpdateProfileAsync(string id, string name, string nickname, string nicknameNormalized, DateTime birthdayUtc, string email)
        {
            var update = Builders<User>.Update
                .Set(u => u.Name, name)
                .Set(u => u.Nickname, nickname)
                .Set(u => u.NicknameNormalized, nicknameNormalized)
                .Set(u => u.Birthday, birthdayUtc)
                .Set(u => u.Email, email);

            await _context.Users.UpdateOneAsync(u => u.Id == id, update);
        }

        public async Task<(byte[]? Data, string? ContentType, DateTime? UpdatedAt)> GetAvatarAsync(string id)
        {
            var user = await _context.Users.Find(u => u.Id == id)
                .Project(u => new { u.AvatarData, u.AvatarContentType, u.AvatarUpdatedAt })
                .FirstOrDefaultAsync();

            return user == null
                ? (null, null, null)
                : (user.AvatarData, user.AvatarContentType, user.AvatarUpdatedAt);
        }

        public async Task<bool> UpdateAvatarAsync(string id, byte[] data, string contentType, DateTime updatedAtUtc)
        {
            var update = Builders<User>.Update
                .Set(u => u.AvatarData, data)
                .Set(u => u.AvatarContentType, contentType)
                .Set(u => u.AvatarUpdatedAt, updatedAtUtc);

            var result = await _context.Users.UpdateOneAsync(u => u.Id == id, update);
            return result.ModifiedCount > 0;
        }

        public async Task<bool> DeleteAvatarAsync(string id)
        {
            var update = Builders<User>.Update
                .Set(u => u.AvatarData, null)
                .Set(u => u.AvatarContentType, null)
                .Set(u => u.AvatarUpdatedAt, null);

            var result = await _context.Users.UpdateOneAsync(u => u.Id == id, update);
            return result.ModifiedCount > 0;
        }

        public async Task<bool> DeleteStreamerAsync(string id)
        {
            var result = await _context.Users.DeleteOneAsync(u => u.Id == id && u.Role == "Streamer");
            return result.DeletedCount > 0;
        }
    }
}
