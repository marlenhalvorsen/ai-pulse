using System.Net;
using System.Text.Json;
using AiPulse.Application.Interfaces;
using AiPulse.Infrastructure.Fetchers;
using AiPulse.Domain.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace AiPulse.Tests.Api;

public class IngestEndpointTests
{
    private const string RefreshPath = "/api/ingest/refresh";
    private const string Secret = "test-ingest-secret";

    private const string RedditListing = """
        {"data":{"children":[{"data":{"id":"a","title":"AI news","permalink":"/r/artificial/comments/a/news"}}]}}
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-secret")]
    public async Task PostRefresh_InvalidSecret_Returns401(string? secret)
    {
        using var factory = new ApiFactory(HttpStatusCode.OK, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        if (secret is not null)
            client.DefaultRequestHeaders.Add("X-Ingest-Secret", secret);

        var response = await client.PostAsync(RefreshPath, null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        factory.NewsRequests.Should().Be(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable, HttpStatusCode.BadGateway)]
    public async Task PostRefresh_ReportsCompletedSourceOutcomes(
        HttpStatusCode redditStatus, HttpStatusCode newsStatus, HttpStatusCode expectedStatus)
    {
        using var factory = new ApiFactory(redditStatus, newsStatus);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Ingest-Secret", Secret);

        var response = await client.PostAsync(RefreshPath, null);

        response.StatusCode.Should().Be(expectedStatus);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var outcomes = body.RootElement.GetProperty("sources").EnumerateArray().ToDictionary(
            source => source.GetProperty("source").GetString()!,
            source => source.GetProperty("succeeded").GetBoolean());
        outcomes.Should().BeEquivalentTo(new Dictionary<string, bool>
        {
            ["RedditFetcher"] = redditStatus == HttpStatusCode.OK,
            ["HackerNewsFetcher"] = newsStatus == HttpStatusCode.OK,
            ["PodcastFetcher"] = false
        });
        (await response.Content.ReadAsStringAsync()).Should().NotContain("example.com");
    }

    [Fact]
    public async Task PostRefresh_WhenRedditTimesOut_ReturnsSuccessForHackerNews()
    {
        using var factory = new ApiFactory(HttpStatusCode.OK, HttpStatusCode.OK)
        {
            StallReddit = true
        };
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Ingest-Secret", Secret);

        var response = await client.PostAsync(RefreshPath, null).WaitAsync(TimeSpan.FromSeconds(10));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"source\":\"RedditFetcher\",\"succeeded\":false");
        body.Should().Contain("\"source\":\"HackerNewsFetcher\",\"succeeded\":true");
    }

    [Fact]
    public async Task PostRefresh_WhenPersistenceFails_ReportsSourceFailureAndContinues()
    {
        using var factory = new ApiFactory(HttpStatusCode.OK, HttpStatusCode.OK)
        {
            FailRedditWrite = true
        };
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Ingest-Secret", Secret);

        var response = await client.PostAsync(RefreshPath, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"source\":\"RedditFetcher\",\"succeeded\":false");
        body.Should().Contain("\"source\":\"HackerNewsFetcher\",\"succeeded\":true");
        body.Should().NotContain("private storage detail");
    }

    [Fact]
    public async Task PostRefresh_WaitsForIngestionToFinish()
    {
        using var factory = new ApiFactory(HttpStatusCode.Forbidden, HttpStatusCode.OK);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Ingest-Secret", Secret);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.BeforeNewsResponse = async token =>
        {
            started.TrySetResult();
            await release.Task.WaitAsync(token);
        };

        var request = client.PostAsync(RefreshPath, null);
        try
        {
            var first = await Task.WhenAny(started.Task, request).WaitAsync(TimeSpan.FromSeconds(10));
            first.Should().BeSameAs(started.Task);
            request.IsCompleted.Should().BeFalse();
        }
        finally
        {
            release.TrySetResult();
        }

        (await request).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class ApiFactory(HttpStatusCode redditStatus, HttpStatusCode newsStatus)
        : WebApplicationFactory<Program>
    {
        private readonly string _dbName = $"test-ingest-{Guid.NewGuid():N}";
        private int _newsRequests;
        public bool FailRedditWrite { get; init; }
        public bool StallReddit { get; init; }
        public int NewsRequests => Volatile.Read(ref _newsRequests);
        public Func<CancellationToken, Task>? BeforeNewsResponse { get; set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ProductHunt:DeveloperToken"] = "test-token",
                    ["RedditIngest:Secret"] = Secret,
                    ["TrendRefresh:SourceTimeout"] = StallReddit ? "00:00:02" : "00:01:00",
                    ["ConnectionStrings:DefaultConnection"] = $"DataSource={_dbName};Mode=Memory;Cache=Shared"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ITrendFetcher>();
                services.AddScoped<ITrendFetcher, RedditFetcher>();
                services.AddScoped<ITrendFetcher, HackerNewsFetcher>();
                services.AddScoped<ITrendFetcher, PodcastFetcher>();

                var repository = new Mock<IContentRepository>();
                repository.Setup(repo => repo.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), It.IsAny<CancellationToken>()))
                    .Returns((IEnumerable<ContentItem> items, CancellationToken _) => FailRedditWrite && items.Any()
                        ? Task.FromException(new InvalidOperationException("private storage detail"))
                        : Task.CompletedTask);
                services.RemoveAll<IContentRepository>();
                services.AddSingleton(repository.Object);

                services.AddHttpClient("Reddit").ConfigurePrimaryHttpMessageHandler(
                    () => new TestHandler(async (_, token) =>
                    {
                        if (StallReddit)
                            await Task.Delay(Timeout.InfiniteTimeSpan, token);
                        return Response(redditStatus, RedditListing);
                    }));
                services.AddHttpClient("HackerNews").ConfigurePrimaryHttpMessageHandler(
                    () => new TestHandler(async (_, token) =>
                    {
                        Interlocked.Increment(ref _newsRequests);
                        if (BeforeNewsResponse is not null)
                            await BeforeNewsResponse(token);
                        return Response(newsStatus, "[]");
                    }));
                services.AddHttpClient("Podcasts").ConfigurePrimaryHttpMessageHandler(
                    () => new TestHandler((_, _) => Task.FromResult(Response(HttpStatusCode.ServiceUnavailable, ""))));
            });
        }

        private static HttpResponseMessage Response(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body) };
    }

    private sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            send(request, token);
    }
}
