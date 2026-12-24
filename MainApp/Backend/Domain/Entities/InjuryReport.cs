using System;

namespace MainApp.Domain.Entities
{
    public sealed class InjuryReport
    {
        public int PlayerId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public int TeamId { get; set; }
        public string TeamName { get; set; } = string.Empty;
        public int? FixtureId { get; set; }
        public DateTime? FixtureDate { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }
}
