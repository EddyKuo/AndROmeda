// Time and randomness are injected so tests can run on a fake clock and a
// fixed seed (docs/2-dev/22-server/227-csharp-server-prd.md §5.2 P6). Ticks are
// milliseconds like rathena's gettick(); the client interpolates walking
// from millisecond timestamps (docs/5-research/54-csharp-port/
// 545-architecture-and-scripting.md §1.4).
using System.Diagnostics;

namespace RoServer.Core;

public interface IGameClock
{
    /// <summary>Milliseconds since an arbitrary start, never going back.</summary>
    long NowMs { get; }
}

public sealed class SystemClock : IGameClock
{
    private readonly long _start = Stopwatch.GetTimestamp();
    public long NowMs => (long)Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
}

/// <summary>A clock that only moves when told to (tests, server MCP <c>clock</c>).</summary>
public sealed class ManualClock(long startMs = 0) : IGameClock
{
    private long _now = startMs;
    public long NowMs => Interlocked.Read(ref _now);
    public void Advance(long ms)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ms);
        Interlocked.Add(ref _now, ms);
    }
}

/// <summary>
/// The calendar clock of the game rules (rathena time(nullptr) and localtime): GameWorld.WallClock, a TimeProvider so
/// tests can pass a fake one. Logs and metrics may read the system clock; game rules read this
/// (tests/RoServer.Architecture.Tests/WallClockRules.cs).
/// </summary>
public static class WallClock
{
    /// <summary>time(nullptr): unix seconds.</summary>
    public static long UnixSeconds(this TimeProvider clock) => clock.GetUtcNow().ToUnixTimeSeconds();

    /// <summary>localtime(time(nullptr)) as a DateTime of the provider's local zone.</summary>
    public static DateTime LocalNow(this TimeProvider clock) => clock.GetLocalNow().DateTime;

    /// <summary>The wall clock of the world the player is in (or coming to); the system clock outside a world.</summary>
    public static TimeProvider Of(Units.Player p) => Of(p.Map ?? p.PendingMap);

    /// <summary>The wall clock of the map's world; the system clock for a map outside a world (tests).</summary>
    public static TimeProvider Of(World.MapInstance? map) => map?.World?.WallClock ?? TimeProvider.System;
}

public interface IRandom
{
    /// <summary>0 ≤ result &lt; maxExclusive, like rathena rnd() % n.</summary>
    int Next(int maxExclusive);
    /// <summary>min ≤ result ≤ max.</summary>
    int Between(int min, int max);
}

public sealed class SeededRandom(int seed) : IRandom
{
    private readonly Random _random = new(seed);
    public int Next(int maxExclusive) => _random.Next(maxExclusive);
    public int Between(int min, int max) => _random.Next(min, max + 1);
}
