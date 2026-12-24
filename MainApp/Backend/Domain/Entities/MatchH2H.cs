using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class MatchH2H
    {
        public string Id { get; set; } = string.Empty; // Format: "teamId1-teamId2"
        public List<Fixture> Fixtures { get; set; } = new();
    }
}
