// The work the stop waits for (code review R9-3): also work begun while it waits, and a failure does not end the wait.
using RoServer.Modules.Network;

namespace RoServer.Integration.Tests;

public sealed class RunningTasksTests
{
    [Fact]
    public async Task TheDrainAlsoWaitsForWorkBegunMeanwhile()
    {
        var running = new RunningTasks();
        TaskCompletionSource first = new(), second = new();
        _ = running.Add(first.Task);
        var drain = running.DrainAsync();
        _ = running.Add(second.Task);
        first.SetException(new InvalidOperationException("the first failed"));
        Assert.False(drain.IsCompleted);
        second.SetResult();
        await drain.WaitAsync(TimeSpan.FromSeconds(10));
        await running.DrainAsync().WaitAsync(TimeSpan.FromSeconds(10)); // nothing left
    }
}
