using Application.Interfaces;
using Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System;
using System.Threading.Tasks;

namespace Api.Seed
{
    public static class StreamerUserSeeder
    {
        public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, IHostEnvironment env)
        {
            var enabledValue = configuration["SeedStreamer:Enabled"];
            var enabled = env.IsDevelopment();
            if (!string.IsNullOrWhiteSpace(enabledValue) && bool.TryParse(enabledValue, out var parsedEnabled))
            {
                enabled = parsedEnabled;
            }

            if (!enabled)
            {
                return;
            }

            var username = configuration["SeedStreamer:Username"] ?? "streamer";
            var password = configuration["SeedStreamer:Password"] ?? string.Empty;

            if (string.IsNullOrWhiteSpace(password))
            {
                return;
            }

            var repo = services.GetRequiredService<IUserRepository>();
            var existing = await repo.GetByUsernameAsync(username);
            var hash = BCrypt.Net.BCrypt.HashPassword(password);

            if (existing == null)
            {
                var user = new User
                {
                    Username = username,
                    PasswordHash = hash,
                    Role = "Streamer"
                };

                await repo.CreateAsync(user);
                return;
            }

            if (existing.Role != "Streamer" || !BCrypt.Net.BCrypt.Verify(password, existing.PasswordHash))
            {
                await repo.UpdateCredentialsAsync(username, hash, "Streamer");
            }
        }
    }
}

