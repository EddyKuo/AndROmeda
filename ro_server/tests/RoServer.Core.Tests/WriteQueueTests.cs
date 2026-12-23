// Code review round 8, R8-2 / R9-2: the background database writes (Core/Primitives/WriteQueue.cs).
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

public sealed class WriteQueueTests
{
    private readonly WriteQueue _q = new();
    private readonly List<string> _log = [];
    private void Failed(Exception e) { lock (_log) _log.Add(e.Message); }

    [Fact]
    public async Task WritesRunInOrderAndDrainWaitsForAll()
    {
        var gate = new TaskCompletionSource();
        var done = new List<int>();
        _q.Run(async () => { await gate.Task; done.Add(1); }, Failed);
        _q.Run(() => { done.Add(2); return Task.CompletedTask; }, Failed);
        var drain = _q.DrainAsync();
        Assert.False(drain.IsCompleted);
        gate.SetResult();
        Assert.Equal(0, await drain.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal([1, 2], done);
    }

    [Fact] // a guild job that queues another one (GuildService.CharLeave -> Persist): the old flush missed the second
    public async Task DrainAlsoWaitsForWhatIsQueuedMeanwhile()
    {
        var gate = new TaskCompletionSource();
        var second = false;
        _q.Run(async () =>
        {
            await gate.Task;
            _q.Run(async () => { await Task.Delay(50); second = true; }, Failed);
        }, Failed);
        var drain = _q.DrainAsync();
        gate.SetResult();
        await drain.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(second);
    }

    [Fact] // the write that failed is not the last one: the waiter still learns of it
    public async Task DrainTellsHowManyWritesWereLost()
    {
        _q.Run(() => throw new InvalidOperationException("sync"), Failed);
        _q.Run(async () => { await Task.Yield(); throw new InvalidOperationException("async"); }, Failed);
        var ran = false;
        _q.Run(() => { ran = true; return Task.CompletedTask; }, Failed);
        Assert.Equal(2, await _q.DrainAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(ran);
        Assert.Equal(["sync", "async"], _log);
    }

    [Fact]
    public async Task AWriteWithAttemptsIsTriedAgainBeforeTheNextOne()
    {
        var order = new List<string>();
        var tries = 0;
        _q.Run(() =>
        {
            order.Add("a");
            return ++tries < 3 ? throw new InvalidOperationException("down") : Task.CompletedTask;
        }, Failed, attempts: 3);
        _q.Run(() => { order.Add("b"); return Task.CompletedTask; }, Failed);
        Assert.Equal(0, await _q.DrainAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(["a", "a", "a", "b"], order);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task AFailingReportDoesNotStopTheQueue()
    {
        _q.Run(() => throw new InvalidOperationException("x"), _ => throw new InvalidOperationException("log"));
        var ran = false;
        _q.Run(() => { ran = true; return Task.CompletedTask; }, Failed);
        Assert.Equal(1, await _q.DrainAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(ran);
    }
}
