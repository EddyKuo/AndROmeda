// SlowHandler: a packet handler that does not come back is named in the log. Before, such a connection only went quiet.
using RoServer.Modules.Network;

namespace RoServer.Integration.Tests;

public sealed class SlowHandlerTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(40);

    [Fact]
    public async Task AHandlerThatHangsIsNamedAgainAndAgainAndOnceMoreWhenItCameBack()
    {
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var twice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new TaskCompletionSource();
        var watch = SlowHandler.WatchAsync(handler.Task, () => "0x0089 CZ_TEST of conn 7 (Hero)", Short, line =>
        {
            lines.Enqueue(line);
            if (lines.Count == 2) twice.TrySetResult();
        });
        await twice.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.False(watch.IsCompleted); // the next packet still waits: the order of the packets stays
        Assert.All(lines, l => Assert.Contains("0x0089 CZ_TEST of conn 7 (Hero) is still being handled", l));

        handler.SetResult();
        await watch.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Contains("was done after", lines.Last());
    }

    [Fact]
    public async Task AQuickHandlerSaysNothing()
    {
        var lines = new List<string>();
        await SlowHandler.WatchAsync(Task.CompletedTask, () => throw new InvalidOperationException("not asked"), Short, lines.Add);
        await SlowHandler.WatchAsync(Task.Delay(1), () => "x", TimeSpan.FromSeconds(60), lines.Add);
        Assert.Empty(lines);
    }

    /// <summary>Also a TimeoutException of the handler itself (Npgsql) is the caller's, not taken for the watch's own.</summary>
    [Fact]
    public async Task TheHandlersOwnErrorGoesToTheCaller()
    {
        var handler = new TaskCompletionSource();
        var watch = SlowHandler.WatchAsync(handler.Task, () => "x", TimeSpan.FromSeconds(60), _ => { });
        handler.SetException(new TimeoutException("the database"));
        Assert.Equal("the database", (await Assert.ThrowsAsync<TimeoutException>(() => watch)).Message);
    }
}
