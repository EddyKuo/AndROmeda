// Status changes kept over logout (Status/ScData.cs): what chrif_save_scdata writes after map_quit's filter, and how
// chrif_load_scdata starts it again (status_change_start with SCSTART_LOADED). Expected values follow rathena
// (commit 1c33058): chrif.cpp:1274-1350, map.cpp:2266-2292, status.cpp:10812, 13026-13051, 13183.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class ScDataTests
{
    private sealed record Env(GameWorld World, ManualClock Clock, MapInstance Map)
    {
        public T On<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => r = f());
            Map.Actor.Pump();
            return r;
        }

        public void Advance(long ms)
        {
            Clock.Advance(ms);
            Map.Actor.Pump();
        }
    }

    private static Env New(BattleConfig? battle = null)
    {
        var d = TestData.Data(battle);
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 30), 30).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Skills = SkillData_.Skills, StatusChanges = SkillData_.StatusChanges,
        };
        var clock = new ManualClock(50_000);
        var world = new GameWorld(data, clock) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        return new Env(world, clock, map);
    }

    private static Player Login(Env e, int n = 1)
    {
        var row = new CharacterRow { CharId = 5_100_000 + n, AccountId = 5_200_000 + n, Name = "Keeper", LastMap = "test", LastX = 10, LastY = 10, BaseLevel = 50, Hp = 500, MaxHp = 500, Vit = 1 };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = e.World.Data.Status.Calc(p);
        e.Map.Actor.Post(() => e.Map.Add(p));
        e.Map.Actor.Pump();
        return p;
    }

    [Fact]
    public void TimedStatusesSaveTheTimeLeftAndInfiniteOnesMinusOne()
    {
        var e = New();
        var p = Login(e);
        Assert.True(e.On(() => StatusChange.Start(e.Map, null, p, Sc.Blessing, 10000, 7, 0, 0, 0, 60_000, ScStart.NoAvoid)));
        Assert.True(e.On(() => StatusChange.Start(e.Map, null, p, Sc.Endure, 10000, 3, 0, 0, 0, 20_000, ScStart.NoAvoid)));
        Cart.Load(p, e.World.Data, 2, []); // SC_PUSH_CART val1 2, no timer
        e.Advance(15_000);
        var rows = e.On(() => ScData.Capture(p, e.Map.Now, e.World.Data)).ToDictionary(r => r.Type);
        Assert.Equal(new ScDataRow(Sc.Blessing, 45_000, 7, 7, 0, 0), rows[Sc.Blessing]);
        Assert.Equal(5_000, rows[Sc.Endure].Tick);
        Assert.Equal(new ScDataRow(Sc.PushCart, ScData.InfiniteTick, 2, 0, 0, 0), rows[Sc.PushCart]);
    }

    [Fact]
    public void MapQuitFiltersNoSaveInfiniteAndDebuffs()
    {
        var e = New();
        var p = Login(e);
        e.On(() => StatusChange.Start(e.Map, null, p, Sc.TrickDead, 10000, 1, 0, 0, 0, 1000, ScStart.NoAvoid)); // NoSave
        e.On(() => StatusChange.Start(e.Map, null, p, Sc.Endure, 10000, 1, 0, 0, 1, 1000, ScStart.NoAvoid)); // val4 1: infinite, NoSaveInfinite
        e.On(() => StatusChange.Start(e.Map, null, p, Sc.Provoke, 10000, 5, 0, 0, 0, 30_000, ScStart.NoAvoid)); // a timed debuff
        e.On(() => StatusChange.Start(e.Map, null, p, Sc.Angelus, 10000, 5, 0, 0, 0, 30_000, ScStart.NoAvoid));
        var types = e.On(() => ScData.Capture(p, e.Map.Now, e.World.Data)).Select(r => r.Type).Order().ToList();
        Assert.Equal([Sc.Provoke, Sc.Angelus], types);

        var off = New(BattleConfig.FromValues(new Dictionary<string, int> { ["debuff_on_logout"] = 1 })); // removes debuffs
        var q = Login(off);
        off.On(() => StatusChange.Start(off.Map, null, q, Sc.Provoke, 10000, 5, 0, 0, 0, 30_000, ScStart.NoAvoid));
        off.On(() => StatusChange.Start(off.Map, null, q, Sc.Angelus, 10000, 5, 0, 0, 0, 30_000, ScStart.NoAvoid));
        Assert.Equal([Sc.Angelus], off.On(() => ScData.Capture(q, off.Map.Now, off.World.Data)).Select(r => r.Type).ToList());
    }

    [Fact]
    public void LoadedStatusesKeepTheirValuesAndTimeLeft()
    {
        var e = New();
        var p = Login(e);
        ScData.SetPending(p, [
            new ScDataRow(Sc.Blessing, 45_000, 7, 7, 0, 0),
            new ScDataRow(Mail.ScDailySendMailCnt, ScData.InfiniteTick, 120, 3, 0, 0),
            new ScDataRow(Sc.Provoke, 10_000, 5, 99, 98, 0), // no val setup: the saved values stay
        ]);
        Assert.Equal(3, ScData.PendingOf(p).Count);
        var saved = e.On(() => ScData.Capture(p, e.Map.Now, e.World.Data)); // not started yet: still saved
        Assert.Contains(saved, r => r.Type == Sc.Blessing && r.Tick == 45_000);
        Assert.Equal(3, e.On(() => ScData.ApplyLoaded(e.Map, p)));
        Assert.Empty(ScData.PendingOf(p));
        var bless = p.Sc.Get(Sc.Blessing)!;
        Assert.Equal((7, 7), (bless.Val1, bless.Val2));
        Assert.Equal(e.Map.Now + 45_000, bless.EndTick);
        var mail = p.Sc.Get(Mail.ScDailySendMailCnt)!;
        Assert.Equal((120, 3, StatusChange.Infinite), (mail.Val1, mail.Val2, mail.EndTick));
        Assert.Equal((99, 98), (p.Sc.Get(Sc.Provoke)!.Val2, p.Sc.Get(Sc.Provoke)!.Val3));
        e.Advance(45_000);
        Assert.False(p.Sc.Has(Sc.Blessing)); // ends when the saved time runs out
        Assert.True(p.Sc.Has(Mail.ScDailySendMailCnt));
    }

    [Fact]
    public void AnIntervalStatusRestartsFromItsNextTick()
    {
        var e = New();
        var p = Login(e);
        // SC_POISON saved 400 ms before its next damage tick, val4 = 2000 ms of poison left after it
        ScData.SetPending(p, [new ScDataRow(Sc.Poison, 400, 1, 0, 0, 2000)]);
        e.On(() => ScData.ApplyLoaded(e.Map, p));
        var poison = p.Sc.Get(Sc.Poison)!;
        Assert.Equal(e.Map.Now + 2400, poison.EndTick); // tick = tick_time + val4
        var hp = p.Character.Hp;
        e.Advance(400);
        Assert.True(p.Character.Hp < hp); // the first interval came after the saved 400 ms
    }

    [Fact]
    public void ThePushCartOfTheCartRowWins()
    {
        var e = New();
        var p = Login(e);
        Cart.Load(p, e.World.Data, 3, []);
        ScData.SetPending(p, [new ScDataRow(Sc.PushCart, ScData.InfiniteTick, 1, 0, 0, 0)]);
        Assert.Equal(0, e.On(() => ScData.ApplyLoaded(e.Map, p)));
        Assert.Equal(3, p.Sc.Get(Sc.PushCart)!.Val1);
    }
}
