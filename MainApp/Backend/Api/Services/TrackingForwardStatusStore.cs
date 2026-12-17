namespace MainApp.Api.Services
{
    public sealed class TrackingForwardStatusStore
    {
        private readonly object _sync = new();
        private TrackingForwardStatusSnapshot _snapshot = new()
        {
            State = "unknown",
            LastUpdatedUtc = DateTime.UtcNow
        };

        public TrackingForwardStatusSnapshot GetSnapshot()
        {
            lock (_sync)
            {
                return _snapshot with { };
            }
        }

        public void MarkSkipped(string reason)
        {
            Update(snapshot => snapshot with
            {
                State = "warning",
                LastUpdatedUtc = DateTime.UtcNow,
                LastAttemptUtc = DateTime.UtcNow,
                LastFailureReason = reason,
                ConsecutiveFailures = snapshot.ConsecutiveFailures + 1
            });
        }

        public void MarkFailure(string reason)
        {
            Update(snapshot => snapshot with
            {
                State = "error",
                LastUpdatedUtc = DateTime.UtcNow,
                LastAttemptUtc = DateTime.UtcNow,
                LastFailureReason = reason,
                ConsecutiveFailures = snapshot.ConsecutiveFailures + 1
            });
        }

        public void MarkSuccess()
        {
            Update(_ => new TrackingForwardStatusSnapshot
            {
                State = "healthy",
                LastUpdatedUtc = DateTime.UtcNow,
                LastAttemptUtc = DateTime.UtcNow,
                LastSuccessUtc = DateTime.UtcNow,
                ConsecutiveFailures = 0,
                LastFailureReason = null
            });
        }

        private void Update(Func<TrackingForwardStatusSnapshot, TrackingForwardStatusSnapshot> updater)
        {
            lock (_sync)
            {
                _snapshot = updater(_snapshot);
            }
        }
    }

    public sealed record TrackingForwardStatusSnapshot
    {
        public string State { get; init; } = "unknown";
        public DateTime LastUpdatedUtc { get; init; }
        public DateTime? LastAttemptUtc { get; init; }
        public DateTime? LastSuccessUtc { get; init; }
        public int ConsecutiveFailures { get; init; }
        public string? LastFailureReason { get; init; }
    }
}
