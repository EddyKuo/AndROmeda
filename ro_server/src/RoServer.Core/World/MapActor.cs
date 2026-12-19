// One map = one queue with a single consumer (914-ro-server-plan.md §5.3 rule 2;
// PRD §3.1 #2, §3.2 #10). Everything that changes this map's state is posted
// here and runs one at a time on the actor; timers (walk steps, skill and
// status expiry, mob AI ticks) live in a binary heap ordered by due time with
// rathena's own push / pop (timer.cpp, BHEAP in db.hpp; TimerHeap below), so timers due
// in the same tick come out in the order rathena's heap gives them. Nothing here blocks: an await inside a posted job
// must come back through Post (rule 3) — CheckAccess catches code that
// touches map state from anywhere else.
// Waits between actors (review I1): a map actor never Asks another actor. The one
// exception is the NPC event actor (WaitsOnMaps): it may Ask a map actor, so no map
// actor may ever Ask or wait on it, or the two could deadlock. CheckCrossActorAsk
// enforces both (throws in DEBUG, logs in Release; MapActorTests
// AskFromInsideAnotherActorIsCaught, TheNpcEventActorMayAskAMap).
using System.Threading.Channels;

namespace RoServer.Core.World;

/// <summary>Handle to a scheduled timer; Cancel is safe to call more than once.</summary>
public sealed class TimerHandle
{
    internal bool Cancelled;
    internal long Interval;
    internal int Failures;
    /// <summary>
    /// What the timer runs; dropped on Cancel. A cancelled timer stays in the queue until it is due, and with the
    /// closure there it kept its Player alive that long: G6 with 500 bots kept every relogged player (bonus_script
    /// timers, 2026-12-12).
    /// </summary>
    internal Action<long>? Action;
    public void Cancel()
    {
        Cancelled = true;
        Action = null;
    }
    public bool IsCancelled => Cancelled;
    /// <summary>When the timer fires next (TimerData.tick); chrif_save_scdata saves the time left to it.</summary>
    public long Due { get; internal set; }
}

public sealed class MapActor
{
    [ThreadStatic] private static MapActor? _current;

    private readonly Channel<Action> _queue = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly TimerHeap _timers = new();

    public MapActor(string name, IGameClock clock)
    {
        Name = name;
        Clock = clock;
        LoopStats = new MapLoopStats(name);
    }

    /// <summary>How long each pump that did work took (MapLoopStats.cs).</summary>
    public MapLoopStats LoopStats { get; }

    public string Name { get; }
    public IGameClock Clock { get; }

    /// <summary>True while this thread is running a job or timer of this actor.</summary>
    public bool IsCurrent => ReferenceEquals(_current, this);

    /// <summary>True while this thread runs a job or timer of any actor (a sync Ask to another actor could deadlock).</summary>
    public static bool InAnyActor => _current is not null;

    /// <summary>Throws unless called from inside this actor (rule 2). Map state setters call it.</summary>
    public void CheckAccess()
    {
        if (!IsCurrent)
            throw new InvalidOperationException($"map {Name}: state touched outside its actor");
    }

    /// <summary>Queues work for this map; safe from any thread.</summary>
    public void Post(Action job)
    {
        if (!_queue.Writer.TryWrite(job)) throw new InvalidOperationException($"map {Name}: queue closed");
    }

    /// <summary>What Ask does when it is called from inside another map actor (review I1).</summary>
    public enum CrossActorAskMode { Allow, Log, Throw }

    /// <summary>
    /// Review I1 guard: a job of map A that asks map B is either blocked on B (A's thread waits on B's queue:
    /// two maps asking each other deadlock, and blocked pool threads starve the other maps) or continues off
    /// A's queue (plan §5.3 rule 3). Debug builds (the tests) throw so violations show up; release builds log.
    /// </summary>
    public static CrossActorAskMode CrossActorAsks { get; set; } =
#if DEBUG
        CrossActorAskMode.Throw;
#else
        CrossActorAskMode.Log;
#endif

    /// <summary>The actor whose job or timer is running on this thread, if any.</summary>
    public static MapActor? Current => _current;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), byte> LoggedCrossAsks = new();

    /// <summary>
    /// The NPC event actor (Host/NpcSetup.cs "npc-events"): scripts without a player run there and read or change
    /// maps through the Game API, like rathena's single map-server thread does. It may wait on a map actor because
    /// no actor ever waits on it (map code only posts to it), so its waits cannot close a cycle. An Ask *to* such
    /// an actor from another actor is still a violation.
    /// </summary>
    public bool WaitsOnMaps { get; init; }

    private void CheckCrossActorAsk()
    {
        if (_current is not { } caller || ReferenceEquals(caller, this)) return;
        if (caller.WaitsOnMaps && !WaitsOnMaps) return;
        var message = $"map {caller.Name}: a job asked map {Name} (cross-actor wait, review I1; a map actor must not wait on another actor)";
        switch (CrossActorAsks)
        {
            case CrossActorAskMode.Throw:
                throw new InvalidOperationException(message);
            case CrossActorAskMode.Log:
                if (LoggedCrossAsks.TryAdd((caller.Name, Name), 0)) // once per pair of maps
                    try { FaultLog(caller, "cross-actor ask", new InvalidOperationException(message + Environment.NewLine + Environment.StackTrace)); } catch { }
                break;
        }
    }

    /// <summary>Runs job on the actor and returns its result to the caller.</summary>
    public Task<T> Ask<T>(Func<T> job)
    {
        CheckCrossActorAsk();
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { tcs.SetResult(job()); }
            catch (Exception e) { tcs.SetException(e); }
        });
        return tcs.Task;
    }

    /// <summary>
    /// Runs job on the actor and hands back its result without anyone waiting on it (PRD §5.12): any actor may call
    /// it, because the caller only attaches a continuation that is posted back to its own queue (plan §5.3 rule 3).
    /// Blocking on the returned task from inside an actor is the cross-actor wait Ask forbids.
    /// </summary>
    public Task<T> Request<T>(Func<T> job)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { tcs.SetResult(job()); }
            catch (Exception e) { tcs.SetException(e); }
        });
        return tcs.Task;
    }

    /// <summary>Calls action(nowMs) once at dueMs (or repeatedly every intervalMs). Actor only.</summary>
    public TimerHandle AddTimer(long dueMs, Action<long> action, long intervalMs = 0)
    {
        CheckAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(intervalMs);
        var handle = new TimerHandle { Interval = intervalMs, Due = dueMs, Action = action };
        _timers.Push(handle);
        return handle;
    }

    /// <summary>
    /// Due time of the timer at the top of the heap, if any. A cancelled timer stays in the heap until it is due, as
    /// delete_timer leaves it there (timer.cpp:302-319): taking it out early would change where the others sit.
    /// </summary>
    public long? NextDue => _timers.Count > 0 ? _timers.Peek().Due : null;

    /// <summary>
    /// Runs every queued job, then every timer due at the clock's current time.
    /// Returns how many jobs and timers ran. The host loop and tests call it.
    /// </summary>
    public int Pump() => Pump(throwFaults: true);

    /// <summary>A repeating timer that throws this many times in a row is cancelled (it would only fail again).</summary>
    public const int MaxTimerFailures = 10;

    /// <summary>Jobs and timers that threw since the actor started (review C3: logged, the loop goes on).</summary>
    public long FaultCount => Interlocked.Read(ref _faults);
    private long _faults;

    /// <summary>Where a failed job or timer is reported; tests may replace it.</summary>
    public static Action<MapActor, string, Exception> FaultLog { get; set; } =
        static (actor, what, ex) => Console.Error.WriteLine($"map {actor.Name}: {what} failed: {ex}");

    /// <summary>
    /// One failing job or timer must not stop the map (review C3; rathena is one loop where a bad packet
    /// or timer only affects itself). Every job and timer runs in its own try/catch; the error is logged
    /// and the next one runs. throwFaults (manual pumping in tests) rethrows them after the pump finished,
    /// so a failed assertion inside a posted job still fails the test.
    /// </summary>
    private int Pump(bool throwFaults)
    {
        var previous = _current;
        _current = this;
        var ran = 0;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        List<Exception>? faults = null;
        void Fault(string what, Exception ex)
        {
            Interlocked.Increment(ref _faults);
            try { FaultLog(this, what, ex); } catch { /* the log must not stop the map either */ }
            if (throwFaults) (faults ??= []).Add(ex);
        }
        void RunJobs()
        {
            while (_queue.Reader.TryRead(out var job))
            {
                if (ReferenceEquals(job, Wake)) continue;
                try { job(); }
                catch (Exception ex) { Fault("job", ex); }
                ran++;
            }
        }
        try
        {
            RunJobs();
            var now = Clock.NowMs;
            // do_timer (timer.cpp:357-412): pop the top while it is due
            while (_timers.Count > 0 && _timers.Peek().Due <= now)
            {
                var t = _timers.Pop();
                var due = t.Due;
                var action = t.Action; // Cancel may run on another thread
                if (t.Cancelled || action is null) continue;
                // timer.cpp:374-380 (rathena 1c33058, GPL-3.0): the function gets the timer's own tick, or the current
                // tick when it ran more than a second late; interval timers re-arm from that tick (timer.cpp:400-404),
                // so a 100 ms unit timer stays on its grid and per-target intervals (tick + interval) do not drift.
                var late = now - due > 1000;
                try
                {
                    action(late ? now : due);
                    t.Failures = 0;
                }
                catch (Exception ex)
                {
                    Fault("timer", ex);
                    if (++t.Failures >= MaxTimerFailures && t.Interval > 0)
                    {
                        t.Cancel();
                        try { FaultLog(this, $"timer cancelled after {MaxTimerFailures} failures in a row", ex); } catch { }
                    }
                }
                ran++;
                if (t.Interval > 0 && !t.Cancelled)
                {
                    t.Due = (late ? now : due) + t.Interval;
                    _timers.Push(t); // push_timer_heap after the function (timer.cpp:400-405)
                }
                // Jobs posted by the timer run before the next timer, as in rathena's loop.
                RunJobs();
            }
        }
        finally
        {
            _current = previous;
            if (ran > 0) LoopStats.Record(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, ran);
        }
        if (faults is not null)
            throw faults.Count == 1 ? faults[0] : new AggregateException($"map {Name}: {faults.Count} jobs or timers failed", faults);
        return ran;
    }

    /// <summary>Queued by the wake timer and by the stop: ends the wait for work, and the pump skips it (not a job).</summary>
    private static readonly Action Wake = static () => { };

    /// <summary>
    /// Host loop: pump, then sleep until new work or the next timer. Never ends on a failed job (review C3).
    /// The only wait is for the queue; the next timer is a wake-up job from one System.Threading.Timer per actor, moved
    /// with Change. Batch 12 found the old linked CancellationTokenSource + CancelAfter threw an OperationCanceledException
    /// on every timer wake-up (about 2,400 a second on the acceptance server, idle or not); the 2026-12-18 load run found
    /// the Task.Delay + Task.WhenAny that replaced it, and the stop token registered on every wait, near the top of the
    /// profile (237 loaded maps waking ten times a second each).
    /// </summary>
    public async Task RunAsync(CancellationToken stop)
    {
        using var wake = new Timer(static s => ((MapActor)s!)._queue.Writer.TryWrite(Wake), this, Timeout.Infinite, Timeout.Infinite);
        using var stopped = stop.Register(static s => ((MapActor)s!)._queue.Writer.TryWrite(Wake), this);
        _running = true;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    Pump(throwFaults: false);
                    var next = NextDue;
                    var wait = next is null ? Timeout.Infinite : Math.Min(int.MaxValue, Math.Max(0, next.Value - Clock.NowMs)); // Change takes up to ~49 days
                    if (wait == 0) continue;
                    if (_queue.Reader.TryPeek(out _)) continue; // work came in while the pump ran the timers
                    wake.Change(wait, (long)Timeout.Infinite);
                    await _queue.Reader.WaitToReadAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    // Only the loop itself can get here (jobs and timers are caught in Pump); keep the map alive.
                    Interlocked.Increment(ref _faults);
                    try { FaultLog(this, "loop", ex); } catch { }
                }
            }
        }
        finally { _running = false; }
    }

    private volatile bool _running;

    /// <summary>True while RunAsync pumps this actor (the host); tests that pump by hand leave it false, so waiting on an Ask would hang.</summary>
    public bool IsRunning => _running;
}

/// <summary>
/// rathena's timer heap: a binary heap of timers ordered by tick alone, with BHEAP_PUSH and BHEAP_POP (BHEAP_POPINDEX at
/// 0) exactly as db.hpp has them, so timers due in the same tick come out in rathena's order rather than the order they
/// were added. BHEAP_PUSH moves a new timer above a parent with the same tick (it stops only on a strictly smaller one),
/// and BHEAP_POPINDEX moves the last timer to the top and down past any child that is smaller, taking the left child
/// when the two children tie. With nothing else in the heap, three timers added for the same tick come out newest
/// first; with more timers around, the order depends on where each one landed.
/// </summary>
// Ported from rathena src/common/db.hpp:1487-1498 (BHEAP_PUSH), 1527 and 1556-1589 (BHEAP_POP / BHEAP_POPINDEX) and
// src/common/timer.cpp:38-47 (DIFFTICK_MINTOPCMP), 208-213 (push_timer_heap), 357-412 (do_timer) (commit 1c33058), GPL-3.0
internal sealed class TimerHeap
{
    private TimerHandle[] _heap = new TimerHandle[256]; // BHEAP_ENSURE(timer_heap, 1, 256)
    public int Count { get; private set; }

    public TimerHandle Peek() => _heap[0];

    /// <summary>DIFFTICK_MINTOPCMP: negative when a goes on top.</summary>
    private static int Cmp(TimerHandle a, TimerHandle b) => a.Due.CompareTo(b.Due);

    /// <summary>BHEAP_PUSH: insert at the end, then swap with the parent until the parent is strictly smaller.</summary>
    public void Push(TimerHandle t)
    {
        if (Count == _heap.Length) Array.Resize(ref _heap, _heap.Length + 256);
        var i = Count++;
        _heap[i] = t;
        while (i > 0)
        {
            var parent = (i - 1) / 2;
            if (Cmp(_heap[parent], _heap[i]) < 0) break;
            (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);
            i = parent;
        }
    }

    /// <summary>BHEAP_POP = BHEAP_POPINDEX(heap, 0): the last element takes the top and goes down.</summary>
    public TimerHandle Pop()
    {
        var top = _heap[0];
        var n = --Count;
        _heap[0] = _heap[n];
        _heap[n] = null!;
        var i = 0;
        if (i >= n) return top; // removed last, nothing to do
        // the "restore heap property in parents" loop does nothing at index 0
        while (i < n)
        {
            int l = i * 2 + 1, r = i * 2 + 2;
            if ((l >= n || Cmp(_heap[i], _heap[l]) <= 0) && (r >= n || Cmp(_heap[i], _heap[r]) <= 0)) break;
            if (r >= n || Cmp(_heap[l], _heap[r]) <= 0)
            {
                (_heap[i], _heap[l]) = (_heap[l], _heap[i]);
                i = l;
            }
            else
            {
                (_heap[i], _heap[r]) = (_heap[r], _heap[i]);
                i = r;
            }
        }
        return top;
    }
}
