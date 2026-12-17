using System;

namespace MainApp.Domain.Entities
{
    public class AppSetting
    {
        public string Id { get; set; } = string.Empty;
        public int? IntValue { get; set; }
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}

