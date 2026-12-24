using Microsoft.AspNetCore.SignalR;
using System.Threading.Tasks;
using MainApp.Api.Services;

namespace MainApp.Api.Hubs
{
    public class LiveRoomHub : Hub
    {
        private readonly LiveRoomViewerTracker _viewers;

        public LiveRoomHub(LiveRoomViewerTracker viewers)
        {
            _viewers = viewers;
        }

        public Task JoinRoom(string roomId)
        {
            _viewers.Join(roomId, Context.ConnectionId);
            return Task.CompletedTask;
        }

        public Task LeaveRoom(string roomId)
        {
            _viewers.Leave(roomId, Context.ConnectionId);
            return Task.CompletedTask;
        }

        public override Task OnDisconnectedAsync(System.Exception? exception)
        {
            _viewers.RemoveConnection(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
