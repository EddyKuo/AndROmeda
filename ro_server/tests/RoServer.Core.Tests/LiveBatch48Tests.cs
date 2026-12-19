// Live batch 48 (docs/4-status/43-testing/438-ro-server-acceptance.md 第 48 批), rathena commit 1c33058.
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveBatch48Tests
{
    // unit_walktoxy_nextcell with sendMove: clif_move, then clif_walkok (unit.cpp:240-245, 317). A disguised walker's
    // own copy (clif_set_unit_walking's "send to self", clif.cpp:1452-1464) comes before its ZC_NOTIFY_PLAYERMOVE.
    // Live batch 48 dg: rAthena sent the copy's MOVEENTRY first, ro_server the PLAYERMOVE first.
    [Fact]
    public void ADisguisedWalkerSeesItsCopyMoveBeforeItsOwnWalkReply()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        env.Run(() => env.Map.RequestWalk(a, 33, 30));
        var order = ca.Sent.Where(x => x is ZcNotifyMoveentry or ZcNotifyPlayermove).Select(x => x.GetType()).ToArray();
        Assert.Equal([typeof(ZcNotifyMoveentry), typeof(ZcNotifyPlayermove)], order);
        Assert.Equal(unchecked((uint)-a.Id), ca.Of<ZcNotifyMoveentry>().Single().Aid);
    }

    // npc_get_viewdata(JT_INVISIBLE) is npc_viewdb[0], whose look[LOOK_BASE] is JT_INVISIBLE (npc.cpp:898-900, 6328), and
    // clif_spawn, clif_move, clif_getareachar_unit leave such a view out (clif.cpp:1685, 2074). Live batch 48 dg:
    // "@disguise 32767" sent nothing on rAthena; ro_server sent a job 0 unit to the others and a job 0 copy to the player.
    [Fact]
    public void ADisguiseAsJtInvisibleShowsNothing()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.AddPlayer(32, 30, out var cb);
        ca.Clear();
        cb.Clear();
        env.Run(() => Disguise.Set(env.Map, a, 32767, env.Data));
        Assert.Equal(32767, a.Disguise);
        Assert.Empty(cb.Sent.OfType<ZcNotifyNewentry>());
        Assert.Empty(ca.Sent.OfType<ZcNotifyNewentry>());
        cb.Clear();
        ca.Clear();
        env.Run(() => env.Map.RequestWalk(a, 33, 30));
        Assert.Empty(cb.Sent.OfType<ZcNotifyMoveentry>());
        Assert.Empty(ca.Sent.OfType<ZcNotifyMoveentry>());
        Assert.Single(ca.Sent.OfType<ZcNotifyPlayermove>());
    }

    // pc_setcart type 0 ends SC_PUSH_CART (pc.cpp:11277-11279); clif_status_change with flag 0 is ZC_MSG_STATE_CHANGE
    // 0x0196 (clif.cpp:6487-6497). Live batch 48 vw: "@cart 0" sent 0x0196 on rAthena, ZC_MSG_STATE_CHANGE3 on ro_server.
    [Fact]
    public void RemovingTheCartEndsItsIconWithThePlainStateChange()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        Assert.True(env.Run(() => Items.Cart.Set(env.World, p, 1, requireSkill: false)));
        client.Clear();
        Assert.True(env.Run(() => Items.Cart.Set(env.World, p, 0, requireSkill: false)));
        Assert.DoesNotContain(client.Of<ZcMsgStateChange3>(), s => s.Index == Items.Cart.EfstOnPushCart);
        var end = Assert.Single(client.Of<ZcMsgStateChange>(), s => s.Index == Items.Cart.EfstOnPushCart);
        Assert.Equal(((uint)p.AccountId, (byte)0), (end.Aid, end.State));
        // status_change_end before clif_clearcart (pc.cpp:11279-11280)
        var order = client.Sent.Where(x => x is ZcMsgStateChange or ZcCartoff).Select(x => x.GetType()).ToList();
        Assert.Equal([typeof(ZcMsgStateChange), typeof(ZcCartoff)], order);
    }
}
