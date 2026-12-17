using System;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace MainApp.Application.Services
{
    public class AppSettingService
    {
        public const string ViewerActivationDelayDaysKey = "viewer_activation_delay_days";

        private readonly IAppSettingRepository _settings;
        private readonly IConfiguration _configuration;

        public AppSettingService(IAppSettingRepository settings, IConfiguration configuration)
        {
            _settings = settings;
            _configuration = configuration;
        }

        public async Task<int> GetViewerActivationDelayDaysAsync()
        {
            var fromDb = await _settings.GetIntAsync(ViewerActivationDelayDaysKey);
            if (fromDb.HasValue && fromDb.Value >= 0) return fromDb.Value;

            var fallbackStr = _configuration["ViewerActivation:DefaultDelayDays"];
            var fallback = int.TryParse(fallbackStr, out var parsed) ? parsed : 0;
            return Math.Max(0, fallback);
        }

        public Task SetViewerActivationDelayDaysAsync(int days)
        {
            if (days < 0) throw new ArgumentException("Days must be >= 0.");
            return _settings.SetIntAsync(ViewerActivationDelayDaysKey, days, DateTime.UtcNow);
        }
    }
}

