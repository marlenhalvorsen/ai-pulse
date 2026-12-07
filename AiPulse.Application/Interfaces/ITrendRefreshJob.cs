using AiPulse.Application.DTOs;

namespace AiPulse.Application.Interfaces;

public interface ITrendRefreshJob
{
    Task<TrendRefreshResult> ExecuteAsync(CancellationToken cancellationToken = default);
}
