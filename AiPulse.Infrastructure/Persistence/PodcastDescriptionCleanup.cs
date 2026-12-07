using AiPulse.Application.Interfaces;
using AiPulse.Domain.Models;
using Microsoft.EntityFrameworkCore;

namespace AiPulse.Infrastructure.Persistence;

public class PodcastDescriptionCleanup
{
    private readonly AppDbContext _db;
    private readonly ITrendFetcher _podcastFetcher;
    private readonly IContentRepository _repository;

    public PodcastDescriptionCleanup(AppDbContext db, ITrendFetcher podcastFetcher, IContentRepository repository)
    {
        _db = db;
        _podcastFetcher = podcastFetcher;
        _repository = repository;
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        IEnumerable<ContentItem> items;
        try
        {
            items = await _podcastFetcher.FetchAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            // Keep the existing cache when the configured feeds are unavailable.
            return;
        }

        if(!items.Any())
            return;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        await _db.Database.ExecuteSqlRawAsync(
            "DELETE FROM ContentItems WHERE ContentType = 'Podcast'",
            cancellationToken);

        await _repository.UpsertAsync(items, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }
}
