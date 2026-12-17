namespace MainApp.Domain.Entities
{
    public class Team
    {
        public int Id { get; set; } // API-Football ID
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Country { get; set; } = string.Empty;
        public int? Founded { get; set; }
        public bool? National { get; set; }
        public string Logo { get; set; } = string.Empty;
        public int? VenueId { get; set; }
    }
}
