// The Script of a status in db/re/status.yml, which status_calc_pc runs for every running status (status.cpp:4187-4201,
// commit 1c33058): foods, ATK / MATK potions, speed potions, element armours, SC_ITEMSCRIPT. ro_server read the table
// without them, so 168 statuses had an icon and no effect.
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class StatusScriptTests(ServerFixture f)
{
    private async Task<(TestClient Client, Player Player)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync();
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        for (var i = 0; i < 200 && p.Map is null; i++) await Task.Delay(50); // the map's thread puts the player down
        return (c, p);
    }

    private static Task<T> On<T>(Player p, Func<T> read) => p.Map!.Actor.Ask(read);

    private static Task<bool> Start(Player p, int type, int val1, int val2 = 0) =>
        On(p, () => StatusChange.Start(p.Map!, p, p, type, 10000, val1, val2, 0, 0, 60000, ScStart.NoAvoid));

    [Fact]
    public void EveryScriptOfTheTableIsReadAndParses()
    {
        var scripts = Enumerable.Range(0, 2000).Select(i => f.Server.World.Data.StatusChanges.Get(i)).Where(s => s?.Script is not null).ToList();
        Assert.True(scripts.Count > 150, $"{scripts.Count} scripts");
        var runner = Assert.IsType<RoServer.Bootstrap.ItemScriptBridge>(f.Server.World.Data.Status.Scripts).Runner;
        Assert.Empty(scripts.Where(s => runner.Compile(s!.Script!.Script!) is null).Select(s => s!.Name));
    }

    [Fact]
    public async Task FoodsAndPotionsRaiseTheStatus()
    {
        var (c, p) = await EnterAsync();
        await using var _ = c;
        var (str, hit, flee, atk, matk, speed) = await On(p, () => (p.Status.Str, p.Status.Hit, p.Status.Flee, p.Status.Eatk, p.Status.MatkMin, p.Status.Speed));
        Assert.True(await Start(p, 203, 10)); // SC_STRFOOD: Lv 10 STR food
        Assert.Equal(str + 10, await On(p, () => p.Status.Str));
        Assert.True(await Start(p, 209, 30)); // SC_HITFOOD
        Assert.Equal(hit + 30, await On(p, () => p.Status.Hit));
        Assert.True(await Start(p, 210, 30)); // SC_FLEEFOOD
        Assert.Equal(flee + 30, await On(p, () => p.Status.Flee));
        Assert.True(await Start(p, 61, 20)); // SC_ATKPOTION: Box of Resentment
        Assert.Equal(atk + 20, await On(p, () => p.Status.Eatk));
        Assert.True(await Start(p, 62, 20)); // SC_MATKPOTION: Box of Drowsiness
        Assert.Equal(matk + 20, await On(p, () => p.Status.MatkMin));
        Assert.True(await Start(p, 59, 25)); // SC_SPEEDUP0,180000,25: bSpeedRate
        Assert.True(await On(p, () => p.Status.Speed) < speed);

        await On(p, () => StatusChange.End(p.Map!, p, 203));
        Assert.Equal(str, await On(p, () => p.Status.Str)); // gone with the status
    }

    [Fact]
    public async Task ItemScriptStatusRunsTheScriptOfTheItemInVal1()
    {
        // sc_start2 SC_ITEMSCRIPT,180000,4121,EFST_FOOD_BASICHIT: the script of Phreeoni Card (bonus bHit,100)
        var (c, p) = await EnterAsync();
        await using var _ = c;
        var hit = await On(p, () => p.Status.Hit);
        Assert.True(await Start(p, 289, 4121, 71));
        Assert.Equal(hit + 100, await On(p, () => p.Status.Hit));
        await On(p, () => StatusChange.End(p.Map!, p, 289));
        Assert.Equal(hit, await On(p, () => p.Status.Hit));
    }
}
