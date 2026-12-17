using System.Threading.Tasks;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/venues")]
    public class VenuesController : ControllerBase
    {
        private readonly VenueService _venueService;

        public VenuesController(VenueService venueService)
        {
            _venueService = venueService;
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetVenueById(int id)
        {
            var venue = await _venueService.GetByIdAsync(id);
            if (venue == null) return NotFound();
            return Ok(venue);
        }
    }
}
