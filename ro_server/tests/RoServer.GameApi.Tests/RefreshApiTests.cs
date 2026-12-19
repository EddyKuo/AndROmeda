// tail51 Game API 0.54: Admin.Refresh / Admin.RefreshAll (@refresh, @refreshall). Expected packets follow rathena
// src/map/clif.cpp:9839-9918 clif_refresh and 9810-9837 clif_refresh_storagewindow (commit 1c33058).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class RefreshApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static void ClearSent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) c.Sent.Clear(); }
    private static CallContext Gm(Player p) => new(Caller.Gm(p.AccountId, 99), p.CharId);

    private int Index<T>(List<IPacket> sent, Func<T, bool>? match = null) where T : IPacket =>
        sent.FindIndex(x => x is T t && (match is null || match(t)));

    [Fact]
    public async Task RefreshSendsTheMapAgainInClifRefreshOrder()
    {
        var p = _w.AddPlayer("Refresh51", x: 150, y: 150);
        var other = _w.AddPlayer("RefreshSeen51", x: 152, y: 150);
        var m = p.Map!;
        await m.Actor.Ask(() => { RoServer.Core.Skills.SpiritBalls.Add(m, p, 600_000, 5); RoServer.Core.Skills.SpiritBalls.Add(m, p, 600_000, 5); return 0; });
        ClearSent(p);
        ClearSent(other);
        Assert.True(_w.Api.Admin.Refresh(Gm(p)).Ok);

        var sent = Sent(p);
        Assert.IsType<ZcNpcackMapmove>(sent[0]); // clif_changemap first
        Assert.Equal(("prontera.gat", 150, 150), (System.Text.Encoding.ASCII.GetString(((ZcNpcackMapmove)sent[0]).MapName).TrimEnd('\0'),
            (int)((ZcNpcackMapmove)sent[0]).X, (int)((ZcNpcackMapmove)sent[0]).Y));
        int[] order =
        [
            Index<ZcInventoryStart>(sent), // clif_inventorylist
            Index<ZcSendSwapEquipitemInfo>(sent), // clif_equipswitch_list
            Index<ZcParChange>(sent, x => x.VarId == Sp.Weight),
            Index<ZcParChange>(sent, x => x.VarId == Sp.MaxWeight),
            Index<ZcCouplestatus>(sent, x => x.StatusType == Sp.Str),
            Index<ZcSpirits>(sent, x => x.Aid == (uint)p.Id), // clif_spiritball(sd, sd, SELF)
            Index<ZcNotifyStandentry>(sent, x => x.Aid == (uint)other.Id), // clif_getareachar
            Index<ZcChangeDirection>(sent, x => x.SrcId == (uint)p.Id), // clif_changed_dir(SELF)
            Index<ZcNotifyActorinit>(sent), // clif_loadConfirm
        ];
        Assert.All(order, i => Assert.True(i >= 0));
        Assert.Equal(order.Order().ToArray(), order);
        Assert.Equal(2, sent.OfType<ZcSpirits>().Single(x => x.Aid == (uint)p.Id).Num);
        Assert.Empty(Sent(other)); // nothing went to the area
    }

    [Fact]
    public void ADeadPlayerGetsTheDeathAgainInsteadOfTheDirection()
    {
        var p = _w.AddPlayer("RefreshDead51", x: 150, y: 160);
        p.Character.MaxHp = p.Character.Hp = 50;
        Assert.True(_w.Api.Player.Kill(TestWorld.Npc(p)).Ok);
        ClearSent(p);
        Assert.True(_w.Api.Admin.Refresh(Gm(p)).Ok);
        var sent = Sent(p);
        Assert.Contains(sent, x => x is ZcNotifyVanish { Type: 1 } v && v.Gid == (uint)p.Id); // clif_clearunit_single(CLR_DEAD)
        Assert.DoesNotContain(sent, x => x is ZcChangeDirection d && d.SrcId == (uint)p.Id);
    }

    [Fact]
    public void ADisguiseIsPutOnAgainAndAnOpenStorageListedAgain()
    {
        var p = _w.AddPlayer("RefreshDisguise51", x: 150, y: 170);
        Assert.True(_w.Api.Unit.SetDisguise(TestWorld.Npc(p), 1002).Value);
        StorageState.Of(p).Open = true;
        ClearSent(p);
        Assert.True(_w.Api.Admin.Refresh(Gm(p)).Ok);
        var sent = Sent(p);
        var selfId = unchecked((uint)-p.Id);
        // pc_disguise(sd, 0) then pc_disguise(sd, disguise): the copy goes away and comes back, after clif_loadConfirm
        var actorInit = Index<ZcNotifyActorinit>(sent);
        var gone = sent.FindIndex(actorInit, x => x is ZcNotifyVanish v && v.Gid == selfId);
        var back = sent.FindIndex(actorInit, x => x is ZcNotifyNewentry n && n.Aid == selfId);
        Assert.True(gone > actorInit && back > gone);
        Assert.Equal(1002, p.Disguise);
        // clif_refresh_storagewindow: storage_flag 1 lists the storage last
        var storage = sent.FindLastIndex(x => x is ZcInventoryStart { InvType: 2 });
        Assert.True(storage > back);
        Assert.IsType<ZcNotifyStoreitemCountinfo>(sent.Last());
    }

    [Fact]
    public void TheMapsWeatherComesAfterTheUnitsAround()
    {
        // clif_weather_check (clif.cpp:1587-1618): MF_SNOW -> EF_SNOW (162), MF_FIREWORKS -> EF_POKJUK, EF_THROWITEM2, EF_POKJUK_SOUND
        var p = _w.AddPlayer("RefreshSnow51", map: "geffen", x: 119, y: 59);
        _w.World.MapFlags.Values[("geffen", Weather.Snow)] = 1;
        _w.World.MapFlags.Values[("geffen", Weather.Fireworks)] = 1;
        try
        {
            ClearSent(p);
            Assert.True(_w.Api.Admin.Refresh(Gm(p)).Ok);
            var effects = Sent(p).OfType<ZcNotifyEffect2>().Where(x => x.Aid == (uint)p.Id).Select(x => (int)x.EffectId).ToArray();
            Assert.Equal(new[] { 162, 297, 299, 301 }, effects);
        }
        finally
        {
            _w.World.MapFlags.Values.TryRemove(("geffen", Weather.Snow), out _);
            _w.World.MapFlags.Values.TryRemove(("geffen", Weather.Fireworks), out _);
        }
    }

    [Fact]
    public void RefreshAllReachesEveryOnlinePlayerAndNeedsAGm()
    {
        var a = _w.AddPlayer("RefreshAllA51", x: 140, y: 150);
        var b = _w.AddPlayer("RefreshAllB51", map: "izlude", x: 128, y: 114);
        ClearSent(a);
        ClearSent(b);
        var r = _w.Api.Admin.RefreshAll(Gm(a));
        Assert.True(r.Ok);
        Assert.Equal(2, r.Value);
        Assert.IsType<ZcNpcackMapmove>(Sent(a)[0]);
        Assert.IsType<ZcNpcackMapmove>(Sent(b)[0]);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.RefreshAll(new CallContext(Caller.Npc(1), a.CharId)).Code);
    }
}
