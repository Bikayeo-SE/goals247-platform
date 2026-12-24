using Domain.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    public interface IUserRepository
    {
        Task<User?> GetByIdAsync(string id);
        Task<User?> GetByUsernameAsync(string username);
        Task<User?> GetByNicknameNormalizedAsync(string nicknameNormalized);
        Task<IReadOnlyList<User>> GetAllAsync();
        Task<IEnumerable<User>> GetStreamersAsync();
        Task CreateAsync(User user);
        Task UpdateCredentialsAsync(string username, string passwordHash, string role);
        Task UpdateProfileAsync(string id, string name, string nickname, string nicknameNormalized, DateTime birthdayUtc, string email);
        Task<(byte[]? Data, string? ContentType, DateTime? UpdatedAt)> GetAvatarAsync(string id);
        Task<bool> UpdateAvatarAsync(string id, byte[] data, string contentType, DateTime updatedAtUtc);
        Task<bool> DeleteAvatarAsync(string id);
        Task<bool> DeleteStreamerAsync(string id);
    }
}
