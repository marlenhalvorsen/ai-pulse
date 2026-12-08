using AiPulse.Application.Interfaces;
using AiPulse.Infrastructure.Fetchers;
using AiPulse.Infrastructure.Jobs;
using FluentAssertions;
using Hangfire;
using Hangfire.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AiPulse.Tests.Api;

public class HangfireScheduleTests : IClassFixture<HangfireScheduleTests.ApiFactory>
{
    public class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbName = $"test-schedule-{Guid.NewGuid():N}";
        private readonly string _hangfireName = $"hangfire-schedule-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ProductHunt:DeveloperToken"] = "test-token",
                    ["ConnectionStrings:DefaultConnection"] = $"DataSource={_dbName};Mode=Memory;Cache=Shared",
                    ["ConnectionStrings:HangfireConnection"] = $"DataSource={_hangfireName};Mode=Memory;Cache=Shared"
                }));
        }
    }

    private readonly ApiFactory _factory;

    public HangfireScheduleTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void TrendRefresh_IsRegisteredWithHangfireEvery6Hours()
    {
        using var connection = _factory.Services.GetRequiredService<JobStorage>().GetConnection();
        var job = connection.GetRecurringJobs().Should().ContainSingle(entry => entry.Id == "trend-refresh").Subject;

        job.Cron.Should().Be("0 */6 * * *");
        job.Job.Type.Should().Be<TrendRefreshJob>();
        job.Job.Method.Name.Should().Be(nameof(TrendRefreshJob.ExecuteAsync));
    }

    [Fact]
    public void Startup_RegistersAllProductionFetchers()
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetServices<ITrendFetcher>().Select(fetcher => fetcher.GetType())
            .Should().BeEquivalentTo(new[]
            {
                typeof(RedditFetcher), typeof(HackerNewsFetcher), typeof(ProductHuntFetcher),
                typeof(DevToFetcher), typeof(GitHubTrendingFetcher), typeof(PodcastFetcher)
            });
    }
}
