using System.Text;
using Application.Interfaces;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Api.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddSingleton<MongoDbContext>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IStreamSessionRepository, StreamSessionRepository>();
builder.Services.AddScoped<IStreamerHourlyRateRepository, StreamerHourlyRateRepository>();
builder.Services.AddScoped<ITrackingEventRepository, TrackingEventRepository>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IStreamerService, StreamerService>();
builder.Services.AddHostedService<Api.Services.LiveSessionNotifierService>();
builder.Services.AddSingleton<Api.Services.GeoIpCountryResolver>();
builder.Services.AddSingleton<Api.Services.Goals247SettingsStore>();
builder.Services.AddSingleton<Api.Services.Goals247ViewerUserStore>();
builder.Services.AddHttpClient();

var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var key = Encoding.ASCII.GetBytes(jwtSettings["Secret"]!);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidateAudience = true,
        ValidAudience = jwtSettings["Audience"],
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrWhiteSpace(accessToken) &&
                path.StartsWithSegments("/hubs/live-sessions", StringComparison.OrdinalIgnoreCase))
            {
                context.Token = accessToken;
                return Task.CompletedTask;
            }

            var auth = context.Request.Headers[HeaderNames.Authorization].ToString();
            if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                context.Token = auth.Substring("Bearer ".Length).Trim();
            }

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddSignalR();
builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<Api.Hubs.LiveSessionHub>("/hubs/live-sessions");

using (var scope = app.Services.CreateScope())
{
    await AdminUserSeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Environment);
    await StreamerUserSeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Environment);
}

app.Run();
