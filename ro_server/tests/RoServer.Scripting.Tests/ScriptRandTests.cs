// RO_SCRIPT_RAND=cycle (Rathena/ScriptRand.cs, test tooling for the NPC coverage runs): every rand call site walks its
// range from both ends, so a branch on rand(...) gets both answers within the first calls.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class ScriptRandTests
{
    [Fact]
    public void CycleWalksTheRangeFromBothEnds()
    {
        Assert.Equal([0L, 99, 1, 98, 2], Enumerable.Range(0, 5).Select(k => ScriptRand.Cycle(k, 0, 99)));
        Assert.Equal([1L, 7, 2, 6, 3, 5, 4, 1], Enumerable.Range(0, 8).Select(k => ScriptRand.Cycle(k, 1, 7)));
        // every value of a small range comes up within one round
        Assert.Equal(Enumerable.Range(1, 7).Select(i => (long)i), Enumerable.Range(0, 7).Select(k => ScriptRand.Cycle(k, 1, 7)).Order());
    }

    [Fact]
    public void QueuedNumbersComeFirstClampedIntoTheRange()
    {
        // rand_next (MCP, test tooling): Nia#yagu's three digits, then one past the range (npc/quests/quests_geffen.txt:272-281)
        const int me = 990001, other = 990002;
        Assert.Equal(4, ScriptRand.Queue(me, [3, 5, 7, 42]));
        Assert.Equal(1, ScriptRand.Queue(other, [8]));
        Assert.Equal([3L, 5, 7, 9], Enumerable.Range(0, 4).Select(_ => ScriptRand.Next(null!, 0, 1, 9, me)));
        Assert.Equal(2, ScriptRand.Queue(me, [1, 2]));
        Assert.Equal(0, ScriptRand.Queue(me, [])); // an empty list drops what is left
        Assert.Equal(8, ScriptRand.Next(null!, 0, 1, 9, other)); // each character's own numbers
    }

    [Fact]
    public void RestartBeginsEveryCycleAgain()
    {
        const int pos = 990003; // a call site no other test uses
        var code = new ScriptCode { Code = [], File = "", Line = 0, LineNumbers = [], LinePositions = [] };
        Assert.Equal([1L, 9, 2], Enumerable.Range(0, 3).Select(_ => ScriptRand.Next(code, pos, 1, 9)));
        ScriptRand.Restart();
        Assert.Equal(1, ScriptRand.Next(code, pos, 1, 9));
    }

    [Fact]
    public void OffByDefault()
    {
        if (Environment.GetEnvironmentVariable("RO_SCRIPT_RAND") is null) Assert.False(ScriptRand.On);
    }
}
