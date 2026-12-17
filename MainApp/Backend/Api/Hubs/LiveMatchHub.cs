using Microsoft.AspNetCore.SignalR;
using System;
using System.Threading.Tasks;
using MainApp.Api.Services;

namespace MainApp.Api.Hubs
{
    public class LiveMatchHub : Hub
    {
        private readonly LiveFixtureSubscriptionStore _store;

        public LiveMatchHub(LiveFixtureSubscriptionStore store)
        {
            _store = store;
        }

        public async Task SubscribeFixture(int fixtureId)
        {
            if (fixtureId <= 0) return;
            var group = $"fixture:{fixtureId}";
            await Groups.AddToGroupAsync(Context.ConnectionId, group);
            _store.Subscribe(Context.ConnectionId, fixtureId);
        }

        public async Task UnsubscribeFixture(int fixtureId)
        {
            if (fixtureId <= 0) return;
            var group = $"fixture:{fixtureId}";
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
            _store.Unsubscribe(Context.ConnectionId, fixtureId);
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            _store.UnsubscribeAll(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
