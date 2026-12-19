// rules47a: db/status_disabled.txt. Expected behaviour follows rathena (commit 1c33058), GPL-3.0: status.cpp:15696-15741 and
// 10176-10177 (status_change_isDisabledOnMap_, status_change_clear_onChangeMap, status_change_start),
// db/status_disabled.txt (SC_ENDURE,28 and SC_BERSERK,16), map.cpp:4887 (the zone bits).
using RoServer.Core.Status;
using RoServer.Core.World;

namespace RoServer.GameApi.Tests;

public sealed class StatusDisabledTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static Task<T> Run<T>(Core.Units.Player p, Func<MapInstance, T> job)
    {
        var map = p.Map!;
        return map.Actor.Ask(() => job(map));
    }

    private static Task Run(Core.Units.Player p, Action<MapInstance> job) => Run(p, map => { job(map); return 0; });

    [Fact]
    public void StatusDisabledIsLoaded()
    {
        var db = _w.World.Data.StatusChanges;
        Assert.Equal(28, db.Disabled(Sc.Endure)); // SC_ENDURE,28
        Assert.Equal(16, db.Disabled(db.IdOf("SC_BERSERK")));
        Assert.Equal(0, db.Disabled(Sc.Blessing));
    }

    [Fact]
    public void TheZoneBitsFollowTheRestrictedMapFlag()
    {
        var f = _w.World.MapFlags;
        Assert.False(StatusDisabled.OnMap(_w.World, "prontera", 32));
        f.Values[("prontera", MapFlags.Restricted)] = 1; // zone 1 -> (1 << 2) << 3 = 32
        Assert.True(StatusDisabled.OnMap(_w.World, "prontera", 32));
        Assert.False(StatusDisabled.OnMap(_w.World, "prontera", 64));
        Assert.False(StatusDisabled.OnMap(_w.World, "prontera", 4)); // not a GvG map
        Assert.True(StatusDisabled.OnMap(_w.World, "prontera", 1)); // a normal map (not vs)
    }

    [Fact]
    public async Task EndureCannotStartOnAGvgMapAndEndsWhenThePlayerArrives()
    {
        var p = _w.AddPlayer("Endure47a");
        Assert.True(await Run(p, map => StatusChange.Start(map, p, p, Sc.Endure, 10000, 1, 10000, ScStart.NoAvoid)));
        _w.World.MapFlags.Values[("prontera", MapFlags.Gvg)] = 1; // SC_ENDURE,28: 4 = GvG
        await Run(p, map => StatusDisabled.ClearOnChangeMap(map, p)); // clif_parse_LoadEndAck on the new map
        Assert.False(await Run(p, _ => p.Sc.Has(Sc.Endure)));
        Assert.False(await Run(p, map => StatusChange.Start(map, p, p, Sc.Endure, 10000, 1, 10000, ScStart.NoAvoid)));
        Assert.True(await Run(p, map => StatusChange.Start(map, p, p, Sc.Blessing, 10000, 1, 10000, ScStart.NoAvoid)));
    }
}
