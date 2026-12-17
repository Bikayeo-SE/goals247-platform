using System.Collections.Concurrent;

namespace MainApp.Api.Services
{
    public sealed class LiveRoomViewerTracker
    {
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _roomConnections = new();
        private readonly ConcurrentDictionary<string, string> _connectionToRoom = new();

        public int GetCount(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                return 0;
            }

            return _roomConnections.TryGetValue(roomId, out var connections) ? connections.Count : 0;
        }

        public int Join(string roomId, string connectionId)
        {
            if (string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(connectionId))
            {
                return 0;
            }

            if (_connectionToRoom.TryGetValue(connectionId, out var previousRoom) && previousRoom != roomId)
            {
                Leave(previousRoom, connectionId);
            }

            var connections = _roomConnections.GetOrAdd(roomId, _ => new ConcurrentDictionary<string, byte>());
            connections.TryAdd(connectionId, 0);
            _connectionToRoom[connectionId] = roomId;

            return connections.Count;
        }

        public int Leave(string roomId, string connectionId)
        {
            if (string.IsNullOrWhiteSpace(roomId) || string.IsNullOrWhiteSpace(connectionId))
            {
                return 0;
            }

            if (_roomConnections.TryGetValue(roomId, out var connections))
            {
                connections.TryRemove(connectionId, out _);
                if (connections.IsEmpty)
                {
                    _roomConnections.TryRemove(roomId, out _);
                }

                _connectionToRoom.TryRemove(connectionId, out _);
                return connections.Count;
            }

            _connectionToRoom.TryRemove(connectionId, out _);
            return 0;
        }

        public void RemoveConnection(string connectionId)
        {
            if (string.IsNullOrWhiteSpace(connectionId))
            {
                return;
            }

            if (_connectionToRoom.TryRemove(connectionId, out var roomId))
            {
                if (_roomConnections.TryGetValue(roomId, out var connections))
                {
                    connections.TryRemove(connectionId, out _);
                    if (connections.IsEmpty)
                    {
                        _roomConnections.TryRemove(roomId, out _);
                    }
                }
            }
        }
    }
}

