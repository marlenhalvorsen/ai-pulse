using AiPulse.Application.Interfaces;
using AiPulse.Domain.Enums;
using AiPulse.Domain.Models;
using AiPulse.Infrastructure.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AiPulse.Tests.Infrastructure;

public class TrendRefreshJobTests : IDisposable
{
    private readonly Mock<IContentRepository> _repositoryMock = new();
    private readonly TrendRefreshGate _gate = new();

    public void Dispose() => _gate.Dispose();

    [Fact]
    public async Task ExecuteAsync_WhenFetchersReturnNoItems_PersistsEmptyResultsAndSucceeds()
    {
        var fetcher1 = new Mock<ITrendFetcher>();
        var fetcher2 = new Mock<ITrendFetcher>();
        fetcher1.Setup(f => f.FetchAsync(default)).ReturnsAsync([]);
        fetcher2.Setup(f => f.FetchAsync(default)).ReturnsAsync([]);
        _repositoryMock.Setup(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .Returns(Task.CompletedTask);

        var job = new TrendRefreshJob([fetcher1.Object, fetcher2.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        await job.ExecuteAsync();

        fetcher1.Verify(f => f.FetchAsync(default), Times.Once);
        fetcher2.Verify(f => f.FetchAsync(default), Times.Once);
        _repositoryMock.Verify(r => r.UpsertAsync(It.Is<IEnumerable<ContentItem>>(items => !items.Any()), default), Times.Exactly(2));
    }

    [Fact]
    public async Task ExecuteAsync_UpsertsItemsFromEachFetcher()
    {
        var items1 = new[] { MakeItem("r-1"), MakeItem("r-2") };
        var items2 = new[] { MakeItem("hn-1") };

        var fetcher1 = new Mock<ITrendFetcher>();
        var fetcher2 = new Mock<ITrendFetcher>();
        fetcher1.Setup(f => f.FetchAsync(default)).ReturnsAsync(items1);
        fetcher2.Setup(f => f.FetchAsync(default)).ReturnsAsync(items2);

        var upserted = new List<ContentItem>();
        _repositoryMock
            .Setup(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .Callback<IEnumerable<ContentItem>, CancellationToken>((items, _) => upserted.AddRange(items))
            .Returns(Task.CompletedTask);

        var job = new TrendRefreshJob([fetcher1.Object, fetcher2.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        await job.ExecuteAsync();

        upserted.Should().HaveCount(3);
        upserted.Select(i => i.Id).Should().BeEquivalentTo(["r-1", "r-2", "hn-1"]);
    }

    [Fact]
    public async Task ExecuteAsync_WhenFetcherThrows_ContinuesToNextFetcher()
    {
        var items2 = new[] { MakeItem("hn-1") };

        var failingFetcher = new Mock<ITrendFetcher>();
        var workingFetcher = new Mock<ITrendFetcher>();
        failingFetcher.Setup(f => f.FetchAsync(default)).ThrowsAsync(new HttpRequestException("timeout"));
        workingFetcher.Setup(f => f.FetchAsync(default)).ReturnsAsync(items2);

        var upserted = new List<ContentItem>();
        _repositoryMock
            .Setup(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .Callback<IEnumerable<ContentItem>, CancellationToken>((items, _) => upserted.AddRange(items))
            .Returns(Task.CompletedTask);

        var job = new TrendRefreshJob([failingFetcher.Object, workingFetcher.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        await job.ExecuteAsync();

        upserted.Should().HaveCount(1);
        upserted.Single().Id.Should().Be("hn-1");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExecuteAsync_WhenAllSourcesFail_AttemptsEverySourceAndThrows(bool fetchFails)
    {
        var first = new Mock<ITrendFetcher>();
        var second = new Mock<ITrendFetcher>();
        foreach (var fetcher in new[] { first, second })
        {
            if (fetchFails)
                fetcher.Setup(f => f.FetchAsync(default)).ThrowsAsync(new HttpRequestException("timeout"));
            else
                fetcher.Setup(f => f.FetchAsync(default)).ReturnsAsync([MakeItem("item")]);
        }
        _repositoryMock.Setup(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .ThrowsAsync(new InvalidOperationException("write failed"));
        var job = new TrendRefreshJob([first.Object, second.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        var execute = () => job.ExecuteAsync();

        await execute.Should().ThrowAsync<InvalidOperationException>();
        first.Verify(f => f.FetchAsync(default), Times.Once);
        second.Verify(f => f.FetchAsync(default), Times.Once);
        _repositoryMock.Verify(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default),
            Times.Exactly(fetchFails ? 0 : 2));
    }

    [Fact]
    public async Task ExecuteAsync_WhenOneWriteFails_ContinuesAndSucceedsIfNextWriteSucceeds()
    {
        var first = new Mock<ITrendFetcher>();
        var second = new Mock<ITrendFetcher>();
        first.Setup(f => f.FetchAsync(default)).ReturnsAsync([MakeItem("first")]);
        second.Setup(f => f.FetchAsync(default)).ReturnsAsync([]);
        _repositoryMock.SetupSequence(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .ThrowsAsync(new InvalidOperationException("write failed"))
            .Returns(Task.CompletedTask);
        var job = new TrendRefreshJob([first.Object, second.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        await job.ExecuteAsync();

        second.Verify(f => f.FetchAsync(default), Times.Once);
        _repositoryMock.Verify(r => r.UpsertAsync(It.Is<IEnumerable<ContentItem>>(items => !items.Any()), default), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoFetchers_ThrowsWithoutCallingRepository()
    {
        var job = new TrendRefreshJob([], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        var execute = () => job.ExecuteAsync();

        await execute.Should().ThrowAsync<InvalidOperationException>();
        _repositoryMock.Verify(r => r.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAnotherInstanceIsRefreshing_WaitsForItToFinish()
    {
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstFetcher = new Mock<ITrendFetcher>();
        var secondFetcher = new Mock<ITrendFetcher>();
        firstFetcher.Setup(fetcher => fetcher.FetchAsync(default)).Returns(async () =>
        {
            await releaseFirst.Task;
            return [];
        });
        secondFetcher.Setup(fetcher => fetcher.FetchAsync(default)).ReturnsAsync([]);
        _repositoryMock.Setup(repo => repo.UpsertAsync(It.IsAny<IEnumerable<ContentItem>>(), default))
            .Returns(Task.CompletedTask);
        var firstJob = new TrendRefreshJob([firstFetcher.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);
        var secondJob = new TrendRefreshJob([secondFetcher.Object], _repositoryMock.Object, NullLogger<TrendRefreshJob>.Instance, _gate);

        var firstRun = firstJob.ExecuteAsync();
        var secondRun = secondJob.ExecuteAsync();
        try
        {
            secondFetcher.Verify(fetcher => fetcher.FetchAsync(default), Times.Never);
        }
        finally
        {
            releaseFirst.TrySetResult();
            await Task.WhenAll(firstRun, secondRun).WaitAsync(TimeSpan.FromSeconds(10));
        }

        secondFetcher.Verify(fetcher => fetcher.FetchAsync(default), Times.Once);
    }

    private static ContentItem MakeItem(string id) =>
        new()
        {
            Id = id,
            Title = $"Title {id}",
            Url = $"https://example.com/{id}",
            Source = SourceType.HackerNews,
            ContentType = ContentType.Article,
            Upvotes = 10,
            CommentCount = 2,
            PostedAt = DateTime.UtcNow
        };
}
