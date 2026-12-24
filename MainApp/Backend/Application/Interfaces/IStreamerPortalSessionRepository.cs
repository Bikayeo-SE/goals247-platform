using System.Collections.Generic;
using System.Threading.Tasks;

namespace MainApp.Application.Interfaces
{
    public interface IStreamerPortalSessionRepository
    {
        Task<IReadOnlyList<StreamerPortalSession>> GetActiveAsync(int limit);
        Task<StreamerPortalSession?> GetByIdAsync(string id);
    }

    public class StreamerPortalSession
    {
        public string Id { get; set; } = string.Empty;
        public string StreamerId { get; set; } = string.Empty;
        public string StreamerNickname { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string PushUrl { get; set; } = string.Empty;
        public string PlayUrl { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public System.DateTime CreatedAt { get; set; }
        public System.DateTime? StartDatetime { get; set; }
        public System.DateTime? EndDatetime { get; set; }
    }
}
