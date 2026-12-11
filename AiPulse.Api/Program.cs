using System.Threading.RateLimiting;
using Hangfire.Storage.SQLite;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using AiPulse.Api.Api;
using AiPulse.Api.Configuration;
using AiPulse.Api.Middleware;
using AiPulse.Application.Interfaces;
using AiPulse.Application.UseCases;
using AiPulse.Infrastructure;
using AiPulse.Infrastructure.Fetchers;
using AiPulse.Infrastructure.Jobs;
using AiPulse.Infrastructure.Persistence;
using Hangfire;
using Hangfire.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<GetTrendingItemsQuery>();
builder.Services.AddScoped<GetSourceItemsQuery>();

builder.Services.AddHangfire(config =>
{
    var hangfireConnection = builder.Configuration.GetConnectionString("HangfireConnection");
    var databasePath = new SqliteConnectionStringBuilder(hangfireConnection).DataSource;
    if (string.IsNullOrWhiteSpace(databasePath))
        throw new InvalidOperationException("HangfireConnection must specify a non-empty SQLite DataSource filename.");

    config.UseSQLiteStorage(databasePath);
});
builder.Services.AddHangfireServer();

var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];

var rateLimitingSettings = builder.Configuration.GetSection("RateLimiting").Get<RateLimitingSettings>()
    ?? throw new InvalidOperationException("RateLimiting configuration is required.");
if (!rateLimitingSettings.IsValid)
    throw new InvalidOperationException("RateLimiting:PermitLimit and RateLimiting:WindowSeconds must be positive integers.");

builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = rateLimitingSettings.PermitLimit;
        limiter.Window = TimeSpan.FromSeconds(rateLimitingSettings.WindowSeconds);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 0;
    });
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
}

_ = Task.Run(async () =>
{
    using var scope = app.Services.CreateScope();
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<AppDbContext>();
    var fetcher = sp.GetRequiredService<IEnumerable<ITrendFetcher>>().OfType<PodcastFetcher>().Single();
    var repo = sp.GetRequiredService<IContentRepository>();
    await new PodcastDescriptionCleanup(db, fetcher, repo).RunAsync();
});

app.UseMiddleware<SecurityHeadersMiddleware>();

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

app.UseCors();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();

app.MapTrendingEndpoints();

app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<TrendRefreshJob>(
    "trend-refresh",
    job => job.ExecuteAsync(CancellationToken.None),
    app.Configuration["Hangfire:TrendRefreshCron"]!);

_ = Task.Run(async () =>
{
    try
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TrendRefreshJob>().ExecuteAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Startup trend refresh failed.");
    }
});

app.Run();

public partial class Program { }
