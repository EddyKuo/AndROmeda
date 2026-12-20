using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class MapActorTests
{
    // An upper bound only. The loop answers within 1 ms by itself, but beside the other tests any thread pool work item
    // waits for a free thread (1.7 s measured with this project alone, over 5 s once with all seven, 2026-12-20).
    private static readonly TimeSpan LoopTimeout = TimeSpan.FromSeconds(30);

    private sealed class Counter(MapActor actor)
    {
        private int _value;
        public int Value => _value;
        public void Increment()
        {
            actor.CheckAccess();
            _value++;
        }
    }

    [Fact]
    public void PostedJobsRunInOrderOnPump()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var seen = new List<int>();
        actor.Post(() => seen.Add(1));
        actor.Post(() => seen.Add(2));
        Assert.Empty(seen);
        Assert.Equal(2, actor.Pump());
        Assert.Equal([1, 2], seen);
    }

    [Fact]
    public void TouchingStateOutsideTheActorThrows()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var counter = new Counter(actor);
        Assert.Throws<InvalidOperationException>(counter.Increment);
        actor.Post(counter.Increment);
        actor.Pump();
        Assert.Equal(1, counter.Value);
    }

    // A deliberately wrong "scheduler" that runs jobs on the caller's thread
    // must be caught by CheckAccess (PRD M0-4: the rule test fails on a wrong implementation).
    [Fact]
    public void WrongImplementationThatRunsJobsInlineIsCaught()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var counter = new Counter(actor);
        void WrongPost(Action job) => job();
        Assert.Throws<InvalidOperationException>(() => WrongPost(counter.Increment));
    }

    [Fact]
    public async Task JobsFromManyThreadsAllRunOnTheActor()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var counter = new Counter(actor);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++) actor.Post(counter.Increment);
        })));
        actor.Pump();
        Assert.Equal(8000, counter.Value);
    }

    // G6 with 500 bots (2026-12-12): a cancelled timer stays queued until it is due; its closure must not keep what
    // it captured (a logged-out Player) alive that long.
    [Fact]
    public void ACancelledTimerLetsGoOfWhatItCaptured()
    {
        var actor = new MapActor("prontera", new ManualClock(1000));
        var (handle, captured) = AddCapturingTimer(actor);
        handle.Cancel();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(captured.TryGetTarget(out _));
        // it keeps its place in the heap until it is due, as delete_timer leaves it (timer.cpp:302-319; order46), and is
        // skipped then
        Assert.Equal(1_000_000, actor.NextDue);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (TimerHandle, WeakReference<object>) AddCapturingTimer(MapActor actor)
    {
        var big = new object();
        TimerHandle? handle = null;
        actor.Post(() => handle = actor.AddTimer(1_000_000, _ => GC.KeepAlive(big)));
        actor.Pump();
        return (handle!, new WeakReference<object>(big));
    }

    [Fact]
    public void TimersFireInDueOrderOnlyWhenTheClockReachesThem()
    {
        var clock = new ManualClock(1000);
        var actor = new MapActor("prontera", clock);
        var fired = new List<string>();
        actor.Post(() =>
        {
            actor.AddTimer(1300, _ => fired.Add("b"));
            actor.AddTimer(1150, _ => fired.Add("a"));
            actor.AddTimer(1300, _ => fired.Add("c")); // same due time: rathena's heap order (TimerHeapOrderTests below)
        });
        actor.Pump();
        Assert.Empty(fired);
        clock.Advance(150);
        actor.Pump();
        Assert.Equal(["a"], fired);
        clock.Advance(150);
        actor.Pump();
        // BHEAP: b, then a above it, then c under a; popping a moves c to the top and c ties with b, so c stays
        Assert.Equal(["a", "c", "b"], fired);
    }

    // rathena's timer heap (timer.cpp push_timer_heap / do_timer, db.hpp BHEAP_PUSH / BHEAP_POPINDEX, commit 1c33058):
    // a timer added for a tick already in the heap swaps past its parent with the same tick, and the pop takes the left
    // child on a tie, so same-tick timers do not come out in the order they were added. Expected orders worked by hand
    // from db.hpp:1487-1498 and 1556-1589. Before order46 the actor ran them first in, first out (A B C, A B C D, ...).
    [Theory]
    [InlineData(new long[] { 10, 10, 10 }, "CBA")]
    [InlineData(new long[] { 10, 10, 10, 10 }, "DABC")]
    [InlineData(new long[] { 5, 20, 10, 10, 10, 10, 10 }, "AFCDEGB")]
    public void TimersDueInTheSameTickComeOutInRathenasHeapOrder(long[] dues, string expected)
    {
        var clock = new ManualClock();
        var actor = new MapActor("prontera", clock);
        var fired = new List<char>();
        actor.Post(() =>
        {
            for (var i = 0; i < dues.Length; i++)
            {
                var name = (char)('A' + i);
                actor.AddTimer(dues[i], _ => fired.Add(name));
            }
        });
        actor.Pump();
        clock.Advance(20);
        actor.Pump();
        Assert.Equal(expected, new string([.. fired]));
    }

    // delete_timer leaves the timer in the heap until its tick (timer.cpp:302-319), so a cancelled timer still takes its
    // place: the timers around it come out as if it were there.
    [Fact]
    public void ACancelledTimerKeepsItsPlaceInTheHeapUntilItIsDue()
    {
        var clock = new ManualClock();
        var actor = new MapActor("prontera", clock);
        var fired = new List<char>();
        actor.Post(() =>
        {
            actor.AddTimer(10, _ => fired.Add('A'));
            var b = actor.AddTimer(10, _ => fired.Add('B'));
            actor.AddTimer(10, _ => fired.Add('C'));
            actor.AddTimer(10, _ => fired.Add('D'));
            b.Cancel();
        });
        actor.Pump();
        Assert.Equal(10, actor.NextDue); // the top is D; a cancelled top would still be reported until it is due
        clock.Advance(10);
        actor.Pump();
        Assert.Equal("DAC", new string([.. fired])); // D A B C with B skipped
    }

    [Fact]
    public void RepeatingTimerKeepsItsCadenceAndStopsWhenCancelled()
    {
        var clock = new ManualClock();
        var actor = new MapActor("prontera", clock);
        var ticks = new List<long>();
        TimerHandle? handle = null;
        actor.Post(() => handle = actor.AddTimer(100, now => ticks.Add(now), intervalMs: 100));
        actor.Pump();
        for (var i = 0; i < 3; i++)
        {
            clock.Advance(100);
            actor.Pump();
        }
        Assert.Equal([100L, 200L, 300L], ticks);
        handle!.Cancel();
        clock.Advance(100);
        actor.Pump();
        Assert.Equal(3, ticks.Count);
        Assert.Null(actor.NextDue);
    }

    // timer.cpp:374-380 and 400-404: a timer that runs late gets its own due tick and stays on its grid; one more than a
    // second late gets the current tick and re-arms from it. Live (batch 19): Psychic Wave hit every ~535 ms instead of
    // 500 because each pass used the pump time, so the 3.2 s unit hit 6 times where rathena hit 7.
    [Fact]
    public void ALateTimerGetsItsDueTickUnlessItIsOverASecondLate()
    {
        var clock = new ManualClock();
        var actor = new MapActor("prontera", clock);
        var ticks = new List<long>();
        actor.Post(() => actor.AddTimer(100, now => ticks.Add(now), intervalMs: 100));
        actor.Pump();
        clock.Advance(130);
        actor.Pump();
        clock.Advance(80); // 210
        actor.Pump();
        Assert.Equal([100L, 200L], ticks);
        clock.Advance(1390); // 1600: the 300 timer is 1300 ms late
        actor.Pump();
        Assert.Equal(1600L, ticks[2]);
        clock.Advance(100); // 1700: re-armed from 1600
        actor.Pump();
        Assert.Equal([100L, 200L, 1600L, 1700L], ticks);
    }

    [Fact]
    public void AddingATimerOutsideTheActorThrows()
    {
        var actor = new MapActor("prontera", new ManualClock());
        Assert.Throws<InvalidOperationException>(() => actor.AddTimer(10, _ => { }));
    }

    [Fact]
    public async Task AskReturnsTheResultFromTheActor()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var answer = actor.Ask(() => actor.IsCurrent ? 42 : -1);
        actor.Pump();
        Assert.Equal(42, await answer);
    }

    [Fact]
    public async Task RunAsyncProcessesWorkUntilStopped()
    {
        var actor = new MapActor("prontera", new SystemClock());
        using var stop = new CancellationTokenSource();
        var loop = actor.RunAsync(stop.Token);
        var result = await actor.Ask(() => actor.IsCurrent).WaitAsync(LoopTimeout);
        Assert.True(result);
        stop.Cancel();
        await loop.WaitAsync(LoopTimeout);
    }

    // Batch 12: the loop waits for work and timers without a CancelAfter per wake-up (it threw an
    // OperationCanceledException on every timer); timers and posted work must both still run, and the stop ends it.
    [Fact]
    public async Task RunAsyncWakesForTimersAndWorkAlike()
    {
        var clock = new SystemClock();
        var actor = new MapActor("prontera", clock);
        using var stop = new CancellationTokenSource();
        var ticks = 0;
        actor.Post(() => actor.AddTimer(clock.NowMs + 5, _ => Interlocked.Increment(ref ticks), 5));
        var loop = actor.RunAsync(stop.Token);
        await TestWait.Until(() => Volatile.Read(ref ticks) >= 10);
        for (var i = 0; i < 20; i++) // work posted between timer wake-ups is not lost behind the kept wait
            Assert.True(await actor.Ask(() => actor.IsCurrent).WaitAsync(LoopTimeout));
        stop.Cancel();
        await loop.WaitAsync(LoopTimeout);
    }

    // 2026-12-18 load run: the loop waits only on its queue; the next timer and the stop queue a wake-up that is not a
    // job, so map_loop counts only real jobs and timers, and an idle loop (no timer) still ends on the stop.
    [Fact]
    public async Task RunAsyncWakeUpsAreNotJobsAndTheStopEndsAnIdleLoop()
    {
        var clock = new SystemClock();
        var actor = new MapActor("prontera", clock);
        using var stop = new CancellationTokenSource();
        var fired = 0;
        var loop = actor.RunAsync(stop.Token);
        await actor.Ask(() => actor.AddTimer(clock.NowMs + 30, _ => Interlocked.Increment(ref fired))).WaitAsync(LoopTimeout);
        var until = DateTime.UtcNow + LoopTimeout;
        while (Volatile.Read(ref fired) == 0 && DateTime.UtcNow < until) await Task.Delay(5);
        Assert.Equal(1, Volatile.Read(ref fired));
        await Task.Delay(100); // a late wake-up from the timer would land here
        var stats = actor.LoopStats.Take(reset: false);
        Assert.Equal(2, stats.Jobs); // the Ask's job and the timer; no wake-up counted
        stop.Cancel(); // no timer left: the loop sleeps on the queue until the stop wakes it
        await loop.WaitAsync(LoopTimeout);
        Assert.False(actor.IsRunning);
    }

    // Review C3: a job or timer that throws must not end the map's loop.
    [Fact]
    public void ThrowingJobDoesNotStopTheJobsAfterIt()
    {
        var actor = new MapActor("prontera", new ManualClock());
        var seen = new List<int>();
        actor.Post(() => seen.Add(1));
        actor.Post(() => throw new NullReferenceException("bad handler"));
        actor.Post(() => seen.Add(3));
        // manual pumping reports the failure after every job ran
        Assert.Throws<NullReferenceException>(() => actor.Pump());
        Assert.Equal([1, 3], seen);
        Assert.Equal(1, actor.FaultCount);
        actor.Post(() => seen.Add(4));
        Assert.Equal(1, actor.Pump());
        Assert.Equal([1, 3, 4], seen);
    }

    [Fact]
    public void ThrowingRepeatingTimerKeepsOtherTimersAndIsCancelledAfterRepeatedFailures()
    {
        var clock = new ManualClock();
        var actor = new MapActor("prontera", clock);
        var good = 0;
        TimerHandle? bad = null;
        actor.Post(() =>
        {
            bad = actor.AddTimer(100, _ => throw new InvalidOperationException("bad timer"), intervalMs: 100);
            actor.AddTimer(100, _ => good++, intervalMs: 100);
        });
        actor.Pump();
        for (var i = 0; i < MapActor.MaxTimerFailures; i++)
        {
            clock.Advance(100);
            Assert.Throws<InvalidOperationException>(() => actor.Pump());
        }
        Assert.Equal(MapActor.MaxTimerFailures, good);
        Assert.True(bad!.IsCancelled);
        clock.Advance(100);
        actor.Pump(); // no failure any more
        Assert.Equal(MapActor.MaxTimerFailures + 1, good);
    }

    // Review I1: a job of one map actor that asks another map actor is reported (Debug: thrown).
    [Fact]
    public async Task AskFromInsideAnotherActorIsCaught()
    {
        var a = new MapActor("prontera", new ManualClock());
        var b = new MapActor("geffen", new ManualClock());
        Exception? seen = null;
        a.Post(() =>
        {
            try { _ = b.Ask(() => 1); }
            catch (Exception ex) { seen = ex; }
            _ = a.Ask(() => 2); // asking its own queue is not a cross-actor wait
        });
        a.Pump();
#if DEBUG
        Assert.Equal(MapActor.CrossActorAskMode.Throw, MapActor.CrossActorAsks);
        Assert.IsType<InvalidOperationException>(seen);
        Assert.Contains("geffen", seen!.Message);
#endif
        // from a thread that is no actor (network, MCP, tests) asking is fine
        var answer = b.Ask(() => 42);
        b.Pump();
        Assert.Equal(42, await answer);
    }

    // The NPC event actor may wait on maps (nothing waits on it); a map asking it is still caught.
    [Fact]
    public async Task TheNpcEventActorMayAskAMap()
    {
        var events = new MapActor("npc-events", new ManualClock()) { WaitsOnMaps = true };
        var map = new MapActor("prontera", new ManualClock());
        Task<int>? answer = null;
        Exception? seen = null;
        events.Post(() => answer = map.Ask(() => 7));
        events.Pump();
        map.Pump();
        Assert.Equal(7, await answer!);
        map.Post(() =>
        {
            try { _ = events.Ask(() => 1); }
            catch (Exception ex) { seen = ex; }
        });
        map.Pump();
#if DEBUG
        Assert.IsType<InvalidOperationException>(seen);
#endif
    }

    [Fact]
    public async Task RunAsyncSurvivesAThrowingJobAndAskGetsTheException()
    {
        var actor = new MapActor("prontera", new SystemClock());
        using var stop = new CancellationTokenSource();
        var loop = actor.RunAsync(stop.Token);
        actor.Post(() => throw new InvalidOperationException("posted job failed"));
        var failed = actor.Ask<int>(() => throw new ArgumentException("asked job failed"));
        await Assert.ThrowsAsync<ArgumentException>(() => failed.WaitAsync(LoopTimeout));
        Assert.True(await actor.Ask(() => actor.IsCurrent).WaitAsync(LoopTimeout));
        Assert.False(loop.IsCompleted);
        Assert.True(actor.FaultCount >= 1);
        stop.Cancel();
        await loop.WaitAsync(LoopTimeout);
    }
}
