using System;
using System.Collections.Generic;

namespace MainApp.Domain.Entities
{
    public class League
    {
        public int Id { get; set; } // API-Football ID
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // League, Cup
        public string Logo { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public List<Season> Seasons { get; set; } = new();

        /// <summary>
        /// Crawl priority: 1 = highest (World Cup, Premier League...), 3 = lowest.
        /// </summary>
        public int Tier { get; set; } = 3;
    }

    public class Season
    {
        public int Year { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool Current { get; set; }
    }
}
