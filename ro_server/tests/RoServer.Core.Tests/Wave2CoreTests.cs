// Wave 2 axis B (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §4.3): the online char id index of
// GameWorld, the map plugin listener hooks of UnitMapLifecycle and the skill / item use hook tables.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class Wave2CoreTests
{
    private static GameWorld NewWorld() => new(TestData.Data(), new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };

    private static Player NewPlayer(int charId, int accountId, string name, FakeClient? client = null) =>
        new(client ?? new FakeClient(), accountId, 0, new CharacterRow { CharId = charId, AccountId = accountId, Name = name, LastMap = "test", LastX = 10, LastY = 10 });

    [Fact]
    public void OnlineByCharFollowsAddAndRemove()
    {
        var world = NewWorld();
        var a = NewPlayer(150_001, 2_000_001, "Alpha");
        var b = NewPlayer(150_002, 2_000_002, "Beta");
        Assert.True(world.TryAddOnline(a));
        Assert.True(world.TryAddOnline(b));
        Assert.Same(a, world.OnlineByChar(150_001));
        Assert.Same(b, world.OnlineByChar(150_002));
        Assert.Null(world.OnlineByChar(150_003));

        world.RemoveOnline(a);
        Assert.Null(world.OnlineByChar(150_001));
        Assert.Same(b, world.OnlineByChar(150_002));
    }

    [Fact]
    public void FailedAddLeavesNoCharIdEntry()
    {
        var world = NewWorld();
        var a = NewPlayer(150_001, 2_000_001, "Alpha");
        Assert.True(world.TryAddOnline(a));
        // Same name on another account: refused, and neither index keeps the second player.
        var clash = NewPlayer(150_009, 2_000_009, "alpha");
        Assert.False(world.TryAddOnline(clash));
        Assert.Null(world.OnlineByChar(150_009));
        Assert.Null(world.OnlineByAccount(2_000_009));
        // Same account logging in again while the old player is still online: refused, the old one stays.
        var again = NewPlayer(150_001, 2_000_001, "Alpha");
        Assert.False(world.TryAddOnline(again));
        Assert.Same(a, world.OnlineByChar(150_001));
        // Removing a stale instance does not drop the one that is online.
        world.RemoveOnline(again);
        Assert.Same(a, world.OnlineByChar(150_001));
    }

    private sealed class Recorder(List<string> log, Func<MapInstance, Unit, string> what) : IMapPluginListener
    {
        public bool Throw { get; init; }
        public void OnAfterUnitEntered(MapInstance map, Unit unit) { log.Add("enter " + what(map, unit)); if (Throw) throw new InvalidOperationException("boom"); }
        public void OnBeforeUnitLeave(MapInstance map, Unit unit) { log.Add("leave " + what(map, unit)); if (Throw) throw new InvalidOperationException("boom"); }
    }

    private static (GameWorld World, MapInstance Map) WorldWithMap()
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        return (world, map);
    }

    private static void OnActor(MapInstance map, Action a) { map.Actor.Post(a); map.Actor.Pump(); }

    [Fact]
    public void MapListenersRunAfterEnterAndBeforeLeave()
    {
        var (world, map) = WorldWithMap();
        var log = new List<string>();
        var watcher = new FakeClient();
        var seen = NewPlayer(150_010, 2_000_010, "Watcher", watcher);
        OnActor(map, () => map.Add(seen));
        // What the listener sees: on enter the watcher already got the appear packet, on leave the unit is still on
        // the map and nobody got the vanish packet yet.
        using var reg = world.MapLifecycle.RegisterPluginListener(new Recorder(log, (m, u) =>
            $"{u.Id} onmap={ReferenceEquals(u.Map, m)} appear={watcher.Of<ZcNotifyNewentry>().Count(e => e.Aid == u.Id)} vanish={watcher.Of<ZcNotifyVanish>().Count(e => e.Gid == u.Id)}"));
        var p = NewPlayer(150_011, 2_000_011, "Walker", new FakeClient());
        OnActor(map, () => map.Add(p));
        OnActor(map, () => map.Remove(p, VanishType.Teleport));
        Assert.Equal([$"enter {p.Id} onmap=True appear=1 vanish=0", $"leave {p.Id} onmap=True appear=1 vanish=0"], log);
        Assert.Null(p.Map);
        Assert.Single(watcher.Of<ZcNotifyVanish>(), e => e.Gid == p.Id);
        // Removing a unit that is not on the map tells nobody.
        OnActor(map, () => map.Remove(p, VanishType.Teleport));
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void AThrowingListenerIsReportedAndTheMapCarriesOn()
    {
        var (world, map) = WorldWithMap();
        var log = new List<string>();
        var errors = new List<string>();
        world.MapLifecycle.OnListenerError = (_, e) => errors.Add(e.Message);
        var bad = world.MapLifecycle.RegisterPluginListener(new Recorder(log, (_, u) => "bad " + u.Id) { Throw = true });
        using var good = world.MapLifecycle.RegisterPluginListener(new Recorder(log, (_, u) => "good " + u.Id));
        var p = NewPlayer(150_012, 2_000_012, "Walker", new FakeClient());
        OnActor(map, () => map.Add(p));
        Assert.True(p.OnMap);
        OnActor(map, () => map.Remove(p, VanishType.OutOfSight));
        Assert.Null(p.Map);
        Assert.Equal([$"enter bad {p.Id}", $"enter good {p.Id}", $"leave bad {p.Id}", $"leave good {p.Id}"], log);
        Assert.Equal(["boom", "boom"], errors);

        bad.Dispose();
        bad.Dispose(); // twice is fine
        log.Clear();
        OnActor(map, () => map.Add(p));
        Assert.Equal([$"enter good {p.Id}"], log);
    }

    [Fact]
    public void AMapWithoutAWorldStillRunsTheBuiltInSteps()
    {
        var map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 20), 20).ToArray()), new ManualClock(10_000));
        var p = NewPlayer(150_013, 2_000_013, "Alone", new FakeClient());
        OnActor(map, () => map.Add(p));
        Assert.True(p.OnMap);
        OnActor(map, () => map.Remove(p, VanishType.OutOfSight));
        Assert.False(p.OnMap);
        Assert.Null(p.Map);
    }

    private sealed class PluginSkill(int id) : SkillImpl(id);

    [Fact]
    public void ASkillHookGoesInFrontOfTheBuiltInClassUntilDisposed()
    {
        // 59_999 has no built-in class. Hooks are process-wide, so this test only hooks an id no other test uses.
        const int free = 59_999;
        var basic = SkillImpls.Implemented.First();
        var builtIn = SkillImpls.Get(basic);
        Assert.NotNull(builtIn);
        Assert.Null(SkillImpls.Get(free));

        var mine = new PluginSkill(free);
        using (SkillHooks.Add(mine))
        {
            Assert.Same(mine, SkillImpls.Get(free));
            Assert.Contains(free, SkillHooks.Hooked);
            Assert.Throws<InvalidOperationException>(() => SkillHooks.Add(new PluginSkill(free)));
            Assert.Same(builtIn, SkillImpls.Get(basic)); // other skills are untouched
            Assert.Null(SkillImpls.BuiltIn(free));
        }
        Assert.Null(SkillImpls.Get(free));
        Assert.DoesNotContain(free, SkillHooks.Hooked);
    }

    private sealed class CountingRunner : IItemScriptRunner
    {
        public int Runs;
        public void Run(ItemScriptCall call) => Runs++;
    }

    [Fact]
    public void AnItemUseHookReplacesTheScriptButTheItemIsStillUsedUp()
    {
        const int redPotion = 501;
        var (world, map) = WorldWithMap();
        var runner = new CountingRunner();
        world.Data.Status.Scripts = runner; // this world's own StatusCalcPort (TestData.Status makes a new one)
        var client = new FakeClient();
        var p = NewPlayer(150_020, 2_000_020, "Drinker", client);
        var potion = new InventoryItem { Index = 0, NameId = redPotion, Amount = 3, Identify = true };
        p.Inventory.Add(potion);
        OnActor(map, () => map.Add(p));
        bool Use()
        {
            var ok = false;
            OnActor(map, () => { ItemUse.SetCanUseItemTick(p, 0); ok = ItemUse.Use(world, map, p, potion.Index); });
            return ok;
        }

        var calls = 0;
        var handled = true;
        var reg = world.ItemUseHooks.AddHook(redPotion, (m, who, item) => { calls++; Assert.Same(map, m); Assert.Same(p, who); Assert.Equal(redPotion, item.Id); return handled; });
        Assert.Throws<InvalidOperationException>(() => world.ItemUseHooks.AddHook(redPotion, (_, _, _) => true));

        Assert.True(Use());
        Assert.Equal((1, 0), (calls, runner.Runs)); // the hook took it; the item script did not run
        Assert.Equal(2, potion.Amount); // consumed and acked as usual
        Assert.Single(client.Of<ZcUseItemAck>(), a => a.Result == 1 && a.Amount == 2);

        handled = false; // declining lets the script run
        Assert.True(Use());
        Assert.Equal((2, 1), (calls, runner.Runs));

        reg.Dispose();
        reg.Dispose(); // twice is fine
        Assert.True(world.ItemUseHooks.IsEmpty);
        Assert.True(Use());
        Assert.Equal((2, 2), (calls, runner.Runs));
    }
}
