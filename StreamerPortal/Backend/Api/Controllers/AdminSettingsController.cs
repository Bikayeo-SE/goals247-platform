using System;
using System.Threading.Tasks;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/admin/settings")]
    [Authorize(Roles = "Admin")]
    public sealed class AdminSettingsController : ControllerBase
    {
        private readonly Goals247SettingsStore _settings;

        public AdminSettingsController(Goals247SettingsStore settings)
        {
            _settings = settings;
        }

        [HttpGet("viewer-activation-delay-days")]
        public async Task<IActionResult> GetViewerActivationDelayDays()
        {
            var days = await _settings.GetViewerActivationDelayDaysAsync();
            return Ok(new { days });
        }

        [HttpPut("viewer-activation-delay-days")]
        public async Task<IActionResult> SetViewerActivationDelayDays([FromBody] UpdateActivationDelayDaysRequest request)
        {
            if (request.Days < 0) return BadRequest(new { message = "days_must_be_gte_0" });

            var days = await _settings.SetViewerActivationDelayDaysAsync(request.Days);
            return Ok(new { days });
        }

        public sealed class UpdateActivationDelayDaysRequest
        {
            public int Days { get; set; }
        }
    }
}
