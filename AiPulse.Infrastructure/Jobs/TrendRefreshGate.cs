namespace AiPulse.Infrastructure.Jobs;

public sealed class TrendRefreshGate : IDisposable
{
    internal SemaphoreSlim Semaphore { get; } = new(1, 1);

    public void Dispose() => Semaphore.Dispose();
}
