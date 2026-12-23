// Background database writes that run one after another (the marketshop and barter stock, parties and friends, guilds,
// the GM command log). Code review round 8 (docs/9-archive/96-reviews/962-ro-server-review-r8.md): R8-2, the stop of
// the server waits for every queue, and R9-2, whoever waits learns how many writes were lost.
namespace RoServer.Core.Primitives;

/// <summary>
/// One line of writes: each starts after the one before it ended, whether that one worked or not. A write that fails is
/// reported and counted; the game state stays as it is.
/// </summary>
public sealed class WriteQueue
{
    /// <summary>The wait before a failed write is tried again (times the attempt).</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly Lock _gate = new();
    private Task _last = Task.CompletedTask;
    private long _failed;

    /// <summary>Writes given up since the queue was made.</summary>
    public long Failed => Interlocked.Read(ref _failed);

    /// <summary>
    /// Queues a write. attempts above 1 only for a write that may run twice (a row replaced or deleted by its key): the
    /// ones behind it wait meanwhile, so the order stays.
    /// </summary>
    public void Run(Func<Task> write, Action<Exception> failed, int attempts = 1)
    {
        lock (_gate)
            _last = _last.ContinueWith(_ => RunOneAsync(write, failed, attempts), CancellationToken.None,
                TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
    }

    private async Task RunOneAsync(Func<Task> write, Action<Exception> failed, int attempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await write().ConfigureAwait(false);
                return;
            }
            catch (Exception e)
            {
                if (attempt >= attempts)
                {
                    Interlocked.Increment(ref _failed);
                    try { failed(e); }
                    catch (Exception report) { Console.Error.WriteLine($"write queue: reporting a failed write: {report.Message}"); } // the queue goes on
                    return;
                }
            }
            await Task.Delay(RetryDelay * attempt).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Waits until the queue is empty, also for writes queued while it waits (a queued job may queue another).
    /// Returns <see cref="Failed"/>.
    /// </summary>
    public async Task<long> DrainAsync()
    {
        while (true)
        {
            Task last;
            lock (_gate) last = _last;
            await last.ConfigureAwait(false);
            lock (_gate)
                if (ReferenceEquals(last, _last)) return Failed;
        }
    }
}
