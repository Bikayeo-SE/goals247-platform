using System;
using System.Threading.Tasks;
using MainApp.Application.DTOs;
using MainApp.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace MainApp.Api.Controllers
{
    [ApiController]
    [Route("api/admin/settings")]
    public class AdminSettingsController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly AppSettingService _settings;

        public AdminSettingsController(IConfiguration configuration, AppSettingService settings)
        {
            _configuration = configuration;
            _settings = settings;
        }

        [HttpGet("viewer-activation-delay-days")]
        public async Task<IActionResult> GetViewerActivationDelayDays()
        {
            if (!IsAdminRequest()) return Unauthorized();
            var days = await _settings.GetViewerActivationDelayDaysAsync();
            return Ok(new { days });
        }

        [HttpPut("viewer-activation-delay-days")]
        public async Task<IActionResult> SetViewerActivationDelayDays([FromBody] UpdateActivationDelayDaysRequest request)
        {
            if (!IsAdminRequest()) return Unauthorized();

            try
            {
                await _settings.SetViewerActivationDelayDaysAsync(request.Days);
                return Ok(new { days = request.Days });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        private bool IsAdminRequest()
        {
            var apiKey = _configuration["Admin:ApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey)) return false;

            var header = Request.Headers["X-Admin-Key"].ToString();
            return !string.IsNullOrWhiteSpace(header) && string.Equals(header.Trim(), apiKey, StringComparison.Ordinal);
        }
    }
}

