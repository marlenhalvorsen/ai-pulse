namespace AiPulse.Application.DTOs;

public sealed record TrendRefreshResult(IReadOnlyList<SourceRefreshResult> Sources);

public sealed record SourceRefreshResult(string Source, bool Succeeded);
