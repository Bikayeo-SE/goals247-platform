using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace MainApp.Api.Services
{
    /// <summary>
    /// Tracks the connections subscribed to a fixture detail so the server only pushes fixtures that have viewers.
    /// In-memory (per API instance).
    /// </summary>
    public sealed class LiveFixtureSubscriptionStore
    {
        // fixtureId -> set(connectionId)
        private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, byte>> _fixtureToConnections = new();

        // connectionId -> set(fixtureId)
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, byte>> _connectionToFixtures = new();

        public void Subscribe(string connectionId, int fixtureId)
        {
            var conns = _fixtureToConnections.GetOrAdd(fixtureId, _ => new ConcurrentDictionary<string, byte>());
            conns[connectionId] = 0;

            var fixtures = _connectionToFixtures.GetOrAdd(connectionId, _ => new ConcurrentDictionary<int, byte>());
            fixtures[fixtureId] = 0;
        }

        public void Unsubscribe(string connectionId, int fixtureId)
        {
            if (_fixtureToConnections.TryGetValue(fixtureId, out var conns))
            {
                conns.TryRemove(connectionId, out _);
                if (conns.IsEmpty)
                {
                    _fixtureToConnections.TryRemove(fixtureId, out _);
                }
            }

            if (_connectionToFixtures.TryGetValue(connectionId, out var fixtures))
            {
                fixtures.TryRemove(fixtureId, out _);
                if (fixtures.IsEmpty)
                {
                    _connectionToFixtures.TryRemove(connectionId, out _);
                }
            }
        }

        public void UnsubscribeAll(string connectionId)
        {
            if (!_connectionToFixtures.TryRemove(connectionId, out var fixtures)) return;

            foreach (var fixtureId in fixtures.Keys)
            {
                if (_fixtureToConnections.TryGetValue(fixtureId, out var conns))
                {
                    conns.TryRemove(connectionId, out _);
                    if (conns.IsEmpty)
                    {
                        _fixtureToConnections.TryRemove(fixtureId, out _);
                    }
                }
            }
        }

        public IReadOnlyList<int> GetSubscribedFixtureIds()
        {
            return _fixtureToConnections.Keys.ToList();
        }

        public bool HasSubscribers(int fixtureId)
        {
            return _fixtureToConnections.TryGetValue(fixtureId, out var conns) && !conns.IsEmpty;
        }
    }
}

