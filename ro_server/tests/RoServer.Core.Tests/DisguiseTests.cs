// @disguise's packets: pc_disguise (rathena src/map/pc.cpp:3053-3096) and the "send to self" copies with the negative id
// in src/map/clif.cpp (clif_clearunit_area 978-981, clif_spawn_unit 1342-1361, clif_changeoption 4401-4407,
// clif_sitting 5337-5345), commit 1c33058.
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class DisguiseTests
{
    [Fact]
    public void OthersSeeTheMonsterAndThePlayerGetsAnInvisibleSelfAndACopy()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.AddPlayer(31, 30, out var cb);
        ca.Clear(); // b's arrival
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data)); // Poring

        Assert.Equal(1002, a.Disguise);
        var selfId = unchecked((uint)-a.Id);

        // the others: vanish, the state, then the player as a Poring (clif_bl_type 0x1)
        Assert.Equal(new[] { typeof(ZcNotifyVanish), typeof(ZcStateChange), typeof(ZcNotifyNewentry) },
            cb.Sent.Where(x => x is ZcNotifyVanish or ZcStateChange or ZcNotifyNewentry).Select(x => x.GetType()).ToArray());
        Assert.Equal((uint)a.Id, cb.Of<ZcNotifyVanish>().Single().Gid);
        Assert.Equal(0, cb.Of<ZcStateChange>().Single().EffectState);
        var seen = cb.Of<ZcNotifyNewentry>().Single();
        Assert.Equal(((uint)a.Id, (byte)1, (short)1002), (seen.Aid, seen.Objecttype, seen.Job));

        // the player: no vanish (clif_clearunit_area runs before sd->disguise is set), the copy's state, itself
        // invisible, then the copy (NPC_MOB_TYPE 0x5)
        Assert.Empty(ca.Of<ZcNotifyVanish>());
        var states = ca.Of<ZcStateChange>().ToList();
        Assert.Equal(2, states.Count);
        Assert.Equal((selfId, 0), (states[0].Aid, (int)states[0].EffectState));
        Assert.Equal(((uint)a.Id, 0x40), (states[1].Aid, (int)states[1].EffectState)); // OPTION_INVISIBLE
        var copy = ca.Of<ZcNotifyNewentry>().Single();
        Assert.Equal((selfId, (byte)5, (short)1002), (copy.Aid, copy.Objecttype, copy.Job));

        // a later look: the disguise stays in the idle packet
        var idle = Assert.IsType<ZcNotifyStandentry>(a.AppearPacket(env.Map.Now, false));
        Assert.Equal(((byte)1, (short)1002), (idle.Objecttype, idle.Job));
    }

    [Fact]
    public void UndisguiseShowsThePlayerAgain()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.AddPlayer(31, 30, out var cb);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        cb.Clear();
        env.Run(() => Disguise.Set(env.Map, a, 0, env.Data));

        Assert.Equal(0, a.Disguise);
        var back = cb.Of<ZcNotifyNewentry>().Single();
        Assert.Equal(((byte)0, (short)0), (back.Objecttype, back.Job)); // a Novice again
        // the copy goes away; nothing with -id after that
        Assert.Equal(unchecked((uint)-a.Id), ca.Of<ZcNotifyVanish>().Single().Gid);
        Assert.Empty(ca.Of<ZcNotifyNewentry>());
        Assert.Equal((uint)a.Id, ca.Of<ZcStateChange>().Single().Aid);
    }

    [Fact]
    public void SittingAndRequestsUseTheCopy()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        env.Run(() => Sitting.NotifySit(env.Map, a));
        Assert.Equal([a.Id, -a.Id], ca.Of<ZcNotifyAct>().Select(x => x.SrcId).ToArray());
        Assert.Equal(a.Id, Disguise.RequestTarget(a, -a.Id));
        Assert.Equal(-5, Disguise.RequestTarget(a, -5));
    }

    [Fact]
    public void HideWhileDisguisedGoesThroughChangeOption()
    {
        // ACMD_FUNC(hide) (atcommand.cpp:1127-1163) ends in clif_changeoption (clif.cpp:4401-4407): a disguised player gets
        // the copy's state and its own invisible state; on showing again clif_insight (clif.cpp:5661-5689) gives each
        // player around the disguise and the hidden player its copy, before the state change (gm49).
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        var b = env.AddPlayer(31, 30, out var cb);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        cb.Clear();
        var selfId = unchecked((uint)-a.Id);
        var order = new List<string>();
        Assert.True(env.Run(() => GmHide.Toggle(env.Map, a, () => order.Add("notice"))));
        Assert.Equal(["notice"], order);
        Assert.Equal(0x40, (int)cb.Of<ZcStateChange>().Single().EffectState);
        Assert.Equal(new[] { (selfId, 0x40), ((uint)a.Id, 0x40) }, ca.Of<ZcStateChange>().Select(x => (x.Aid, (int)x.EffectState)).ToArray());

        ca.Clear();
        cb.Clear();
        Assert.False(env.Run(() => GmHide.Toggle(env.Map, a, null)));
        Assert.Equal(new[] { typeof(ZcNotifyStandentry), typeof(ZcStateChange) },
            cb.Sent.Where(x => x is ZcNotifyStandentry or ZcStateChange).Select(x => x.GetType()).ToArray());
        Assert.Equal(((uint)a.Id, (short)1002), (cb.Of<ZcNotifyStandentry>().Single().Aid, cb.Of<ZcNotifyStandentry>().Single().Job));
        var mine = ca.Sent.Where(x => x is ZcNotifyStandentry { Aid: var id } && id == selfId || x is ZcStateChange).ToList();
        Assert.IsType<ZcNotifyStandentry>(mine[0]); // the copy, sent with b's appear
        Assert.Equal(new[] { (selfId, 0), ((uint)a.Id, 0x40) }, mine.OfType<ZcStateChange>().Select(x => (x.Aid, (int)x.EffectState)).ToArray());
        Assert.Contains(ca.Of<ZcNotifyStandentry>(), x => x.Aid == (uint)b.Id); // clif_insight: b again
    }

    [Theory]
    [InlineData(1002, true)] // a monster
    [InlineData(111, true)] // 44 < id < 126
    [InlineData(500, true)] // 400 < id < 1000
    [InlineData(139, true)] // HIDDEN_WARP_NPC
    [InlineData(32767, true)] // JT_INVISIBLE
    [InlineData(200, false)] // no monster with that id, outside the NPC ranges
    public void TheClassesDisguiseTakes(int id, bool ok)
    {
        Assert.Equal(ok, Disguise.IsClass(TestData.Data(), id));
    }
}
