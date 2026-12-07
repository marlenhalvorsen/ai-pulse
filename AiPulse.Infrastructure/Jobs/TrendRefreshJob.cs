using AiPulse.Application.DTOs;
using AiPulse.Application.Interfaces;
using AiPulse.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiPulse.Infrastructure.Jobs;

public class TrendRefreshJob(
    IEnumerable<ITrendFetcher> fetchers,
    IServiceScopeFactory scopeFactory,
    IOptions<TrendRefreshSettings> settings,
    ILogger<TrendRefreshJob> logger) : ITrendRefreshJob
{
    public async Task<TrendRefreshResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        using var writeGate = new SemaphoreSlim(1);
        var outcomes = await Task.WhenAll(fetchers.Select(
            fetcher => RefreshSourceAsync(fetcher, writeGate, cancellationToken)));
        return new TrendRefreshResult(outcomes);
    }

    private async Task<SourceRefreshResult> RefreshSourceAsync(
        ITrendFetcher fetcher, SemaphoreSlim writeGate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var source = fetcher.GetType().Name;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(settings.Value.SourceTimeout);

        try
        {
            var items = await fetcher.FetchAsync(deadline.Token);

            await writeGate.WaitAsync(deadline.Token);
            try
            {
                // A failed EF Core context must not carry changes into the next source.
                await using var scope = scopeFactory.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IContentRepository>();
                await repository.UpsertAsync(items, deadline.Token);
            }
            finally
            {
                writeGate.Release();
            }

            return new(source, Succeeded: true);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Trend refresh failed for {Source} ({ErrorType})", source, ex.GetType().Name);
            return new(source, Succeeded: false);
        }
    }
}
