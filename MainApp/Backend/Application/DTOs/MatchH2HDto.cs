using System.Collections.Generic;

namespace MainApp.Application.DTOs
{
    public class MatchH2HDto
    {
        public string Id { get; set; } = string.Empty;
        public List<FixtureDto> Fixtures { get; set; } = new();
    }
}
