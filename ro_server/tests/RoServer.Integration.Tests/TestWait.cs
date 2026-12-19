// Waiting in tests for something another thread does (a map queue job, a save, a logout) without a fixed sleep: poll the
// condition with a short interval and fail with what was awaited when it does not come within the timeout. The same file
// is in each test project that waits (918-code-review-and-refactor-plan.md axis C item 3).
using System.Runtime.CompilerServices;

namespace RoServer.Integration.Tests;

internal static class TestWait
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private const int IntervalMs = 10;

    /// <summary>Waits until condition is true; between runs after each failed check (for example pumping a map queue).</summary>
    public static async Task Until(Func<bool> condition, TimeSpan? timeout = null, Action? between = null,
        [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var end = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (!condition())
        {
            if (DateTime.UtcNow >= end) Assert.Fail($"timed out after {(timeout ?? DefaultTimeout).TotalSeconds:0.#} s waiting for {what}");
            await Task.Delay(IntervalMs);
            between?.Invoke();
        }
    }

    /// <summary>Waits until the asynchronous condition is true (a map actor Ask, a database read).</summary>
    public static async Task Until(Func<Task<bool>> condition, TimeSpan? timeout = null,
        [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var end = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (!await condition())
        {
            if (DateTime.UtcNow >= end) Assert.Fail($"timed out after {(timeout ?? DefaultTimeout).TotalSeconds:0.#} s waiting for {what}");
            await Task.Delay(IntervalMs);
        }
    }

    /// <summary>Synchronous form for tests that are not async.</summary>
    public static void UntilSync(Func<bool> condition, TimeSpan? timeout = null,
        [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var end = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (!condition())
        {
            if (DateTime.UtcNow >= end) Assert.Fail($"timed out after {(timeout ?? DefaultTimeout).TotalSeconds:0.#} s waiting for {what}");
            Thread.Sleep(IntervalMs);
        }
    }

    /// <summary>Like Until, but answers false at the timeout instead of failing (a retry loop decides what happens next).</summary>
    public static async Task<bool> TryUntil(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (!await condition())
        {
            if (DateTime.UtcNow >= end) return false;
            await Task.Delay(IntervalMs);
        }
        return true;
    }
}
