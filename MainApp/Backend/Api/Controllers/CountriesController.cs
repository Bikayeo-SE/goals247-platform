using System.Threading.Tasks;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/v1/countries")]
    public class CountriesController : ControllerBase
    {
        private readonly CountryService _countryService;

        public CountriesController(CountryService countryService)
        {
            _countryService = countryService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAllCountries()
        {
            var countries = await _countryService.GetAllAsync();
            return Ok(countries);
        }

        [HttpGet("{code}")]
        public async Task<IActionResult> GetCountryByCode(string code)
        {
            var country = await _countryService.GetByCodeAsync(code);
            if (country == null) return NotFound();
            return Ok(country);
        }
    }
}
