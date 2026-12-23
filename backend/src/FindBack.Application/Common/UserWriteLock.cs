namespace FindBack.Application.Common;

/// <summary>
/// Runs one person's create requests one after another, so parallel requests cannot all pass a limit or duplicate
/// check before the first is saved. Per process: with several API instances, a burst can exceed a limit by at most
/// one item per instance.
/// </summary>
public sealed class UserWriteLock
{
    private readonly SemaphoreSlim[] _stripes = Enumerable.Range(0, 256).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<IDisposable> AcquireAsync(Guid userId, CancellationToken ct)
    {
        var stripe = _stripes[(uint)userId.GetHashCode() % _stripes.Length];
        await stripe.WaitAsync(ct);
        return new Releaser(stripe);
    }

    private sealed class Releaser(SemaphoreSlim stripe) : IDisposable
    {
        public void Dispose() => stripe.Release();
    }
}
