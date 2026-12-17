using System;
using System.Threading.Tasks;

namespace MainApp.Application.Interfaces
{
    public interface IStreamerPortalUserRepository
    {
        Task<StreamerPortalUserAvatar?> GetAvatarAsync(string streamerId);
    }

    public sealed class StreamerPortalUserAvatar
    {
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = string.Empty;
        public DateTime UpdatedAtUtc { get; set; }
    }
}

