using System;

namespace MainApp.Domain.Entities
{
    public class Country
    {
        public string Code { get; set; } = string.Empty; // e.g. "GB"
        public string Name { get; set; } = string.Empty;
        public string Flag { get; set; } = string.Empty;
    }
}
