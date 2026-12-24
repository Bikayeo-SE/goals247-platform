using System.Security.Claims;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Application.Services;
using Microsoft.AspNetCore.SignalR;

namespace MainApp.Api.Hubs
{
    public class LiveRoomCommentHub : Hub
    {
        private readonly IViewerUserRepository _users;
        private readonly LiveRoomCommentService _commentService;

        public LiveRoomCommentHub(IViewerUserRepository users, LiveRoomCommentService commentService)
        {
            _users = users;
            _commentService = commentService;
        }

        public Task JoinRoom(string roomId)
        {
            return string.IsNullOrWhiteSpace(roomId)
                ? Task.CompletedTask
                : Groups.AddToGroupAsync(Context.ConnectionId, roomId);
        }

        public Task LeaveRoom(string roomId)
        {
            return string.IsNullOrWhiteSpace(roomId)
                ? Task.CompletedTask
                : Groups.RemoveFromGroupAsync(Context.ConnectionId, roomId);
        }

        public async Task SendComment(string roomId, string content)
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) throw new HubException("Unauthorized");

            var user = await _users.GetByIdAsync(userId);
            if (user == null) throw new HubException("Unauthorized");
            if (!user.IsActive) throw new HubException("Inactive");

            var dto = await _commentService.CreateAsync(roomId, user, content);
            await Clients.Group(roomId).SendAsync("ReceiveComment", dto);
        }
    }
}

