// Test tooling for the NPC coverage runs (PRD §9.4 V4, tools/gate/npc_coverage.py --rand), not in rAthena: makes the
// script command rand (Commands/Rand.cs) predictable, so that both arms of a branch on rand(...) are reached by a
// crawler that talks to the same NPC again and again. Off unless the environment variable RO_SCRIPT_RAND is set when
// the server starts; then it replaces rnd_value for rand only (other random rolls of the server are untouched):
//
//   RO_SCRIPT_RAND=cycle    every call site (script and bytecode position) walks its range from both ends:
//                           min, max, min + 1, max - 1, ... and then again. "rand(100) < 30" gets both answers on the
//                           first two calls, "rand(1,7) == 2" by the fourth.
//   RO_SCRIPT_RAND=seed:N   one System.Random(N) for every rand call: the same run gives the same numbers in the same
//                           order (as long as the calls come in the same order).
//
// In either mode the server MCP's rand_next (admin, test databases) queues numbers for one character: the next rand
// calls of scripts attached to that character return them first, whatever their call site (clamped into the call's
// range), without moving the cycle of those call sites. Scripts of no one or of other characters (timers on every map)
// do not take them. A walkthrough sets the three digits of Nia#yagu's number game that way (npc/quests/quests_geffen.txt:272-281): under
// cycle every call site of the loop returns the same digit, so the loop that wants three different ones never ends.
//
// Never set it on a server players use: quest rewards and gambling NPCs then pay out in a known order.
using System.Collections.Concurrent;
using System.Globalization;

namespace RoServer.Scripting.Rathena;

public static class ScriptRand
{
    private static readonly string? Mode = Environment.GetEnvironmentVariable("RO_SCRIPT_RAND") is { Length: > 0 } m ? m.Trim() : null;
    private static readonly ConcurrentDictionary<(ScriptCode, int), long> Calls = new();
    private static readonly ConcurrentDictionary<int, ConcurrentQueue<long>> Queued = new();
    private static readonly Random? Seeded = Mode is { } s && s.StartsWith("seed:", StringComparison.OrdinalIgnoreCase)
        && int.TryParse(s.AsSpan(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? new Random(n) : null;

    /// <summary>RO_SCRIPT_RAND is "cycle" or "seed:N".</summary>
    public static bool On { get; } = Seeded is not null || string.Equals(Mode, "cycle", StringComparison.OrdinalIgnoreCase);

    /// <summary>The number rand returns at this call site, in [minimum, maximum]; charId is the attached player (st->rid).</summary>
    public static long Next(ScriptCode code, int pos, long minimum, long maximum, int charId = 0)
    {
        if (minimum > maximum) (minimum, maximum) = (maximum, minimum); // rnd_value takes the range either way round
        if (charId > 0 && Queued.TryGetValue(charId, out var mine) && mine.TryDequeue(out var queued)) return Math.Clamp(queued, minimum, maximum);
        if (Seeded is not null)
        {
            lock (Seeded) return Seeded.NextInt64(minimum, maximum + 1);
        }
        return Cycle(Calls.AddOrUpdate((code, pos), 0, (_, k) => k + 1), minimum, maximum);
    }

    /// <summary>
    /// rand_next: the numbers the next rand calls of the character's scripts return, in order, before the mode's own
    /// numbers; an empty list drops the numbers still queued for the character. Returns how many are queued.
    /// </summary>
    public static int Queue(int charId, IReadOnlyList<long> values)
    {
        var q = Queued.GetOrAdd(charId, _ => new ConcurrentQueue<long>());
        if (values.Count == 0) q.Clear();
        foreach (var v in values) q.Enqueue(v);
        return q.Count;
    }

    /// <summary>rand_next restart: every call site starts its cycle again, so a walk does not depend on what ran before it.</summary>
    public static void Restart() => Calls.Clear();

    /// <summary>The k-th number (0-based) of the sequence min, max, min + 1, max - 1, ... over [minimum, maximum].</summary>
    public static long Cycle(long k, long minimum, long maximum)
    {
        var span = (ulong)(maximum - minimum) + 1; // values in the range (at least 2)
        var i = (ulong)k % span;
        var step = (long)(i / 2);
        return i % 2 == 0 ? minimum + step : maximum - step;
    }
}
