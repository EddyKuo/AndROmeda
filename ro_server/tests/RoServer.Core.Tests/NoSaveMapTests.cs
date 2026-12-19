// MF_NOSAVE (Player.SaveTo, pc_makesavestatus pc.cpp:1385-1411): batch 12 found that bots logging out on bat_a01
// ("nosave SavePoint", npc/mapflag/nosave.txt) came back inside the battleground map instead of at their save point.
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class NoSaveMapTests
{
    private static Player New(MarketEnv env)
    {
        var p = env.AddPlayer(12, 14, out _);
        p.Character.SaveMap = "prontera";
        p.Character.SaveX = 156;
        p.Character.SaveY = 191;
        return p;
    }

    [Fact]
    public void AnOrdinaryMapSavesWhereThePlayerStands()
    {
        var env = new MarketEnv();
        var p = New(env);
        env.Run(() => p.SaveTo(p.Character));
        Assert.Equal(("test", 12, 14), (p.Character.LastMap, (int)p.Character.LastX, (int)p.Character.LastY));
    }

    [Fact]
    public void NoSaveSavePointSavesTheCharactersSavePoint()
    {
        var env = new MarketEnv();
        var p = New(env);
        env.World.MapFlags.Values[("test", MapFlags.NoSave)] = 1;
        env.Run(() => p.SaveTo(p.Character));
        Assert.Equal(("prontera", 156, 191), (p.Character.LastMap, (int)p.Character.LastX, (int)p.Character.LastY));
    }

    [Fact]
    public void OnLogoutTheMapJustLeftDecides()
    {
        // map_quit takes the player off the map before chrif_save: SaveSnapshot passes that map along
        var env = new MarketEnv();
        var p = New(env);
        env.World.MapFlags.Values[("test", MapFlags.NoSave)] = 1;
        env.Run(() => env.Map.Remove(p, VanishType.Retired));
        Assert.Null(p.Map);
        env.Run(() => p.SaveTo(p.Character, env.Map));
        Assert.Equal(("prontera", 156, 191), (p.Character.LastMap, (int)p.Character.LastX, (int)p.Character.LastY));
    }

    [Fact]
    public void NoSaveWithAPointSavesThatPoint()
    {
        var env = new MarketEnv();
        var p = New(env);
        env.World.MapFlags.Values[("test", MapFlags.NoSave)] = 1;
        env.World.MapFlags.NoSavePoints["test"] = ("bat_room", 154, 150);
        env.Run(() => p.SaveTo(p.Character));
        Assert.Equal(("bat_room", 154, 150), (p.Character.LastMap, (int)p.Character.LastX, (int)p.Character.LastY));
    }

    [Fact]
    public void ADeadCharacterIsSavedAtTheSavePoint()
    {
        var env = new MarketEnv();
        var p = New(env);
        env.Run(() => { p.Character.Hp = p.Status.MaxHp; Combat.StatusDamage(env.Map, p, p, 100000, 0); });
        Assert.True(p.IsDead);
        env.Run(() => p.SaveTo(p.Character));
        Assert.Equal(("prontera", 156, 191), (p.Character.LastMap, (int)p.Character.LastX, (int)p.Character.LastY));
    }
}
