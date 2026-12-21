// Code review R7-4: the server's long-running parts (the three listeners, autosave, the timers) are required. Task.WhenAll
// alone waits for all of them, so when one failed (a port taken, a timer that threw) the rest ran on until Ctrl+C and
// the failure stayed unseen. RunAsync stops the others as soon as one fails and then throws that first failure.
using System.Runtime.ExceptionServices;

namespace RoServer.Bootstrap;

public static class RequiredTasks
{
    /// <summary>
    /// Runs every part with one token that is cancelled when <paramref name="stop"/> is, or when a part fails (throws,
    /// also before its first await). Waits for all of them; the first failure is thrown, unchanged. A part cancelled by
    /// the token is not a failure.
    /// </summary>
    public static async Task RunAsync(CancellationToken stop, params Func<CancellationToken, Task>[] parts)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Exception? first = null;
        async Task Guard(Func<CancellationToken, Task> part)
        {
            try { await part(linked.Token); }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref first, ex, null);
                try { linked.Cancel(); }
                catch (AggregateException cb) { Console.Error.WriteLine($"stopping after a failure: {cb.Message}"); }
            }
        }
        await Task.WhenAll(parts.Select(Guard));
        if (first is not null) ExceptionDispatchInfo.Throw(first);
    }
}
