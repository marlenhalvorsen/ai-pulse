using System.Net;
using AiPulse.Application.Interfaces;
using AiPulse.Domain.Models;
using AiPulse.Infrastructure.Configuration;
using AiPulse.Infrastructure.Fetchers;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace AiPulse.Tests.Api;

public class HangfireStorageTests
{
    [Fact]
    public async Task Startup_AbsoluteHangfireConnectionString_CreatesDatabaseAtIntendedPath()
    {
        var directory = Directory.CreateTempSubdirectory("aipulse-hangfire-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "hangfire.db");
            using var factory = new ApiFactory(directory.FullName, $"DataSource={databasePath}");
            using var client = factory.CreateClient();

            var response = await client.GetAsync("/api/trending");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            File.Exists(databasePath).Should().BeTrue();
            using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Job', 'JobQueue', 'DistributedLock')";
            Convert.ToInt64(command.ExecuteScalar()).Should().Be(3);
        }
        finally
        {
            await DeleteDatabaseDirectoryAsync(directory);
        }
    }

    [Fact]
    public async Task Startup_WhenRefreshFails_LogsExceptionAndStillServesRequests()
    {
        var directory = Directory.CreateTempSubdirectory("aipulse-hangfire-");
        try
        {
            using var logger = new StartupRefreshLogger();
            using var factory = new ApiFactory(directory.FullName, $"DataSource={Path.Combine(directory.FullName, "hangfire.db")}");
            using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(logger);
                var failingFetcher = new Mock<ITrendFetcher>();
                failingFetcher.Setup(fetcher => fetcher.FetchAsync(It.IsAny<CancellationToken>()))
                    .ThrowsAsync(new HttpRequestException("Test source failure"));
                services.AddSingleton(failingFetcher.Object);
                var repository = new Mock<IContentRepository>();
                repository.Setup(repo => repo.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(),
                    It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Test write failure"));
                services.RemoveAll<IContentRepository>();
                services.AddSingleton(repository.Object);
            }));
            using var client = host.CreateClient();

            var response = await client.GetAsync("/api/trending");
            var error = await logger.Failure.Task.WaitAsync(TimeSpan.FromSeconds(5));

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            error.Should().BeOfType<InvalidOperationException>()
                .Which.Message.Should().Contain("did not successfully fetch and persist any source");
        }
        finally
        {
            await DeleteDatabaseDirectoryAsync(directory);
        }
    }

    [Theory]
    [InlineData("/api/ingest/reddit")]
    [InlineData("/api/ingest/refresh")]
    public async Task PostIngest_WithHangfireConfigured_ReturnsNotFound(string path)
    {
        var directory = Directory.CreateTempSubdirectory("aipulse-hangfire-");
        try
        {
            using var factory = new ApiFactory(directory.FullName, $"DataSource={Path.Combine(directory.FullName, "hangfire.db")}");
            using var client = factory.CreateClient();

            var response = await client.PostAsync(path, null);

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            await DeleteDatabaseDirectoryAsync(directory);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("DataSource=")]
    [InlineData("DataSource=   ")]
    public async Task Startup_EmptyHangfireFilename_FailsWithClearConfigurationError(string connectionString)
    {
        var directory = Directory.CreateTempSubdirectory("aipulse-hangfire-");
        try
        {
            using var factory = new ApiFactory(directory.FullName, connectionString);
            Action start = () => factory.CreateClient();

            start.Should().Throw<InvalidOperationException>()
                .WithMessage("HangfireConnection must specify a non-empty SQLite DataSource filename.");
        }
        finally
        {
            await DeleteDatabaseDirectoryAsync(directory);
        }
    }

    private static async Task DeleteDatabaseDirectoryAsync(DirectoryInfo directory)
    {
        // On Windows a Hangfire SQLite handle can briefly outlive host shutdown.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                directory.Delete(recursive: true);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }
    }

    private sealed class StartupRefreshLogger : ILoggerProvider, ILogger
    {
        public TaskCompletionSource<Exception> Failure { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && exception is not null &&
                formatter(state, exception) == "Startup trend refresh failed.")
                Failure.TrySetResult(exception);
        }

        public void Dispose() { }
    }

    private sealed class ApiFactory(string directory, string hangfireConnection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ProductHunt:DeveloperToken"] = "test-token",
                    ["ConnectionStrings:DefaultConnection"] = new SqliteConnectionStringBuilder
                    {
                        DataSource = Path.Combine(directory, "aipulse.db"),
                        Pooling = false
                    }.ToString(),
                    ["ConnectionStrings:HangfireConnection"] = hangfireConnection
                }));
            builder.ConfigureServices(services =>
            {
                // Preserve the real Hangfire provider, but keep all ingestion offline.
                services.RemoveAll<ITrendFetcher>();
                services.AddScoped<ITrendFetcher>(provider => new PodcastFetcher(
                    provider.GetRequiredService<IHttpClientFactory>(),
                    Options.Create(new PodcastSettings()),
                    provider.GetRequiredService<ILogger<PodcastFetcher>>()));
            });
        }
    }
}
