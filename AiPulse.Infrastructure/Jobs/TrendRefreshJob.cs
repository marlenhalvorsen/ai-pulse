using AiPulse.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace AiPulse.Infrastructure.Jobs;

public class TrendRefreshJob(
    IEnumerable<ITrendFetcher> fetchers,
    IContentRepository repository,
    ILogger<TrendRefreshJob> logger,
    TrendRefreshGate gate)
{
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        await gate.Semaphore.WaitAsync(cancellationToken);
        try
        {
            var anySourceSucceeded = false;
            foreach (var fetcher in fetchers)
            {
                try
                {
                    var items = await fetcher.FetchAsync(cancellationToken);
                    await repository.UpsertAsync(items, cancellationToken);
                    anySourceSucceeded = true;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Fetcher {Fetcher} failed during trend refresh", fetcher.GetType().Name);
                }
            }

            if (!anySourceSucceeded)
                throw new InvalidOperationException("Trend refresh did not successfully fetch and persist any source.");
        }
        finally
        {
            gate.Semaphore.Release();
        }
    }
}
