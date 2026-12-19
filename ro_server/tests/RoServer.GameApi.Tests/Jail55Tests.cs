// jail55: Game API Admin.Jail / JailTime (0.56). Expected values follow rathena (commit 1c33058), GPL-3.0:
// src/map/pc.cpp:15671-15701 pc_jail (sec_pri 49,75 or 24,75; SC_JAILED val1 minutes, INT_MAX for no end, 0 ends it),
// src/map/status.cpp:11704-11720 (val3 / val4 the way back), 10779-10784 (a running jail keeps its jail data),
// 13769-13772 (the way back at the end), and the group level checks of atcommand.cpp:5572, 5608 and 5657.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class Jail55Tests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static CallContext Gm(Player gm) => new(Caller.Gm(gm.AccountId, 99), gm.CharId);

    private static Task<T> Run<T>(MapInstance map, Func<T> job) => map.Actor.Ask(job);

    /// <summary>CZ_NOTIFY_ACTORINIT on the map the player is headed for.</summary>
    private static Task Arrive(Player p)
    {
        var to = p.PendingMap!;
        return Run(to, () => { to.Add(p); return 0; });
    }

    [Fact]
    public async Task JailSendsToSecPriAndUnjailSendsBackWhereTheCharacterWas()
    {
        var gm = _w.AddPlayer("JailGm55", group: 99);
        var pl = _w.AddPlayer("Jailed55", x: 157, y: 190);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Admin.JailTime(Gm(gm), pl.CharId).Code); // You are not in jail.

        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, int.MaxValue).Ok); // @jail
        Assert.Equal(Jail.MapName, pl.PendingMap?.Name);
        Assert.Contains((pl.X, pl.Y), new[] { (49, 75), (24, 75) });
        var index = _w.World.Data.MapIndex;
        var e = pl.Sc.Get(Sc.Jailed)!;
        Assert.Equal(int.MaxValue, e.Val1);
        Assert.Equal(index.IndexOf(Jail.MapName), e.Val2);
        Assert.Equal(index.IndexOf("prontera"), e.Val3);
        Assert.Equal(157 | (190 << 16), e.Val4);
        Assert.Equal(int.MaxValue, _w.Api.Admin.JailTime(Gm(gm), pl.CharId).Value);

        await Arrive(pl);
        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, 0).Ok); // @unjail: pc_jail(sd, 0)
        Assert.Null(pl.Sc.Get(Sc.Jailed));
        Assert.Equal("prontera", pl.PendingMap?.Name);
        Assert.Equal((157, 190), (pl.X, pl.Y));
        Assert.Equal(ResultCode.Unavailable, _w.Api.Admin.JailTime(Gm(gm), pl.CharId).Code);
    }

    [Fact]
    public async Task JailForChangesTheMinutesOfARunningJailAndKeepsTheWayBack()
    {
        var gm = _w.AddPlayer("ForGm55", group: 99);
        var pl = _w.AddPlayer("JailedFor55", x: 150, y: 180);
        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, 30).Ok);
        Assert.Equal(30, _w.Api.Admin.JailTime(Gm(gm), pl.CharId).Value);
        await Arrive(pl);
        var before = pl.Sc.Get(Sc.Jailed)!;
        var (val3, val4) = (before.Val3, before.Val4);

        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, 90).Ok); // sc_start again: val2..val4 kept (status.cpp:10779-10784)
        var after = pl.Sc.Get(Sc.Jailed)!;
        Assert.Equal(90, after.Val1);
        Assert.Equal((val3, val4), (after.Val3, after.Val4));
        Assert.Equal(Jail.MapName, pl.Map?.Name); // no second warp: already in jail

        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, -5).Ok); // pc_jail: a negative time is 0, the end
        Assert.Null(pl.Sc.Get(Sc.Jailed));
        Assert.Equal("prontera", pl.PendingMap?.Name);
        Assert.Equal((150, 180), (pl.X, pl.Y));
    }

    [Fact]
    public void AGmCannotJailAHigherGroupAndOfflineIsNotFound()
    {
        var gm = _w.AddPlayer("LowJailGm55", group: 10);
        var admin = _w.AddPlayer("AdminJail55", group: 99, x: 157);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Jail(new(Caller.Gm(gm.AccountId, 10), gm.CharId), admin.CharId, int.MaxValue).Code);
        Assert.Null(admin.Sc.Get(Sc.Jailed));
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Jail(TestWorld.Npc(gm), admin.CharId, int.MaxValue).Code); // scripts cannot
        Assert.Equal(ResultCode.NotFound, _w.Api.Admin.Jail(Gm(admin), 987654, int.MaxValue).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Admin.JailTime(Gm(admin), 987654).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Admin.JailTime(TestWorld.Npc(gm), gm.CharId).Code); // a read for everyone
    }

    // pc_setpos on a player still loading a map (bl.prev == nullptr) changes where it goes and tags a rewarp
    // (pc.cpp:7115-7120), so SC_JAILED's warps work before CZ_NOTIFY_ACTORINIT too (status.cpp:11708-11713, 13769-13772).
    [Fact]
    public void UnjailBeforeTheJailMapIsLoadedStillSendsBack()
    {
        var gm = _w.AddPlayer("LoadGm55", group: 99);
        var pl = _w.AddPlayer("LoadJail55", x: 157, y: 190);
        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, int.MaxValue).Ok);
        Assert.Equal(Jail.MapName, pl.PendingMap?.Name);
        Assert.Null(pl.Map); // no CZ_NOTIFY_ACTORINIT yet
        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, 0).Ok);
        Assert.Null(pl.Sc.Get(Sc.Jailed));
        Assert.Equal("prontera", pl.PendingMap?.Name);
        Assert.Equal((157, 190), (pl.X, pl.Y));
        Assert.True(pl.Rewarp); // LoadEnd sends the move to prontera
    }

    [Fact]
    public async Task JailWhileLoadingAnotherMapJailsAndKeepsThatMapAsTheWayBack()
    {
        var gm = _w.AddPlayer("LoadGm55b", group: 99);
        var pl = _w.AddPlayer("LoadJail55b", x: 157, y: 190);
        Assert.True(await _w.World.WarpPost(pl, "izlude", 128, 114));
        Assert.Equal("izlude", pl.PendingMap?.Name);
        Assert.True(_w.Api.Admin.Jail(Gm(gm), pl.CharId, int.MaxValue).Ok);
        Assert.Equal(Jail.MapName, pl.PendingMap?.Name);
        Assert.True(pl.Rewarp);
        var e = pl.Sc.Get(Sc.Jailed)!;
        Assert.Equal(_w.World.Data.MapIndex.IndexOf("izlude"), e.Val3); // sd->mapindex: the map being loaded
        Assert.Equal(128 | (114 << 16), e.Val4);
        Assert.Null(Jail.LastPoint(pl)); // not a player leaving the server
    }
}
