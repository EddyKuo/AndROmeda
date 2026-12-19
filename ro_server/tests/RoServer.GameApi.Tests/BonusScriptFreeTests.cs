using RoServer.Core.Status;

namespace RoServer.GameApi.Tests;

/// <summary>
/// unit_free (rathena src/map/unit.cpp:4035-4036): after the logout save every bonus_script entry goes, the permanent
/// ones included, and their timers are cancelled. Before this the timers kept the logged-out Player alive until they
/// were due (G6 with 500 bots, 2026-12-12: every relogged player stayed in memory).
/// </summary>
public sealed class BonusScriptFreeTests
{
    [Fact]
    public void FreeRemovesEveryEntryAndCancelsItsTimer()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("BonusFree1");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.AddBonusScript(ctx, "{ bonus bStr,1; }", 600000, 0, 1, -1).Value);
        Assert.True(w.Api.Unit.AddBonusScript(ctx, "{ bonus bVit,1; }", 600000, BonusScripts.BsfPermanent, 2, -1).Value);
        var entries = BonusScripts.Entries(p).ToList();
        Assert.Equal(2, entries.Count);
        BonusScripts.Free(p);
        Assert.Empty(BonusScripts.Entries(p));
        var timer = typeof(BonusScriptEntry).GetProperty("Timer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.All(entries, e => Assert.True(((RoServer.Core.World.TimerHandle)timer.GetValue(e)!).IsCancelled));
    }
}
