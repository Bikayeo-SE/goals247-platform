using MainApp.Infrastructure;
using MainApp.Application.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.ResponseCaching;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Net.Http.Headers;
using System.Text;
using System.IO.Compression;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();
builder.Services.AddResponseCaching();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<MainApp.Api.Services.TrackingForwardStatusStore>();
builder.Services.AddSingleton<MainApp.Api.Services.LiveRoomViewerTracker>();
builder.Services.AddSingleton<MainApp.Api.Services.LiveFixtureSubscriptionStore>();
builder.Services.AddHostedService<MainApp.Api.Services.LiveMatchNotifierService>();
builder.Services.AddHostedService<MainApp.Api.Services.LiveRoomNotifierService>();

// Response Compression (gzip + brotli)
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "application/json" });
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var jwtSection = builder.Configuration.GetSection("Auth:Jwt");
var jwtSecret = jwtSection["Secret"] ?? string.Empty;
var jwtKey = Encoding.UTF8.GetBytes(jwtSecret);
if (jwtKey.Length < 32) throw new InvalidOperationException("Auth:Jwt:Secret must be at least 32 bytes.");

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
        IssuerSigningKey = new SymmetricSecurityKey(jwtKey),
        ValidateIssuer = true,
        ValidIssuer = jwtSection["Issuer"],
        ValidateAudience = true,
        ValidAudience = jwtSection["Audience"],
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
                path.StartsWithSegments("/hubs/live-comments", StringComparison.OrdinalIgnoreCase))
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

// Add Infrastructure & Application
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.Configure<WorldCupOptions>(builder.Configuration.GetSection("WorldCup"));
builder.Services.Configure<NewsOptions>(builder.Configuration.GetSection("News"));

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();
        var exception = feature?.Error;

        var loggerFactory = context.RequestServices.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger("UnhandledException");
        if (exception != null)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        }

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = 500,
            Title = "Internal Server Error",
            Detail = "An unexpected error occurred.",
            Instance = context.Request.Path
        };
        problem.Extensions["traceId"] = context.TraceIdentifier;

        var json = JsonSerializer.Serialize(problem, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        await context.Response.WriteAsync(json);
    });
});

// Enable Swagger for all environments for testing
app.UseSwagger();
app.UseSwaggerUI();

app.UseResponseCompression();
app.UseResponseCaching();
app.UseCors("AllowAll");

// Disable HttpsRedirection as we don't have SSL configured on the CVM yet
// app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<MainApp.Api.Hubs.LiveMatchHub>("/hubs/live");
app.MapHub<MainApp.Api.Hubs.LiveRoomHub>("/hubs/live-rooms");
app.MapHub<MainApp.Api.Hubs.LiveRoomCommentHub>("/hubs/live-comments");

app.Run();
