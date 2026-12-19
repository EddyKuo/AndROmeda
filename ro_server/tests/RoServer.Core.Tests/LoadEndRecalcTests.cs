// unit48: EnterSequence.LoadEnd starts with a status calculation that sends nothing (p.Status = Calc(p)). rathena's
// clif_parse_LoadEndAck has none there: it sends the values it has (SP_WEIGHT / SP_MAXWEIGHT clif.cpp:10791-10792, the
// map change's SP_STR..SP_LUK and SP_POW..SP_CRT 10990-11003) and recalculates only in the changemap part, FLEE first
// with bg/gvg_flee_penalty (status_calc_bl SCB_FLEE, 11049-11054), then status_calc_pc (11091), whose
// status_calc_bl_ sends every value that changed. The early calculation would hide such a change only if a value
// depended on the map; in ro_server's status_calc_pc that is FLEE alone (StatusCalcPort.MapFleePenalty; itemdb_isNoEquip
// is not ported, and the item scripts that test strcharinfo(3), items 2798 and 15976 of db/re/item_db_equip.yml, give
// only bonuses no packet shows), and FLEE is sent where rathena sends it (MapServer.LoadEnd, live batch 44). These tests
// pin that: the early calculation moves nothing but FLEE. If one fails after a map-dependent rule was added, drop the
// calculation at the top of LoadEnd so the changemap Recalc sends the change, as rathena does.
using System.Reflection;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class LoadEndRecalcTests
{
    private sealed record Env(GameWorld World, MapInstance Map, Player P);

    private static Env New()
    {
        var d = TestData.Data();
        var rows = Enumerable.Repeat(new string('.', 40), 40).ToArray();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(rows), ["other"] = TestData.Grid(rows) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        var row = new CharacterRow
        {
            CharId = 4_300_001, AccountId = 4_400_001, Name = "Loader", LastMap = "test", LastX = 10, LastY = 10,
            SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 50, JobLevel = 10, Str = 30, Agi = 40, Vit = 20, Int = 10,
            Dex = 35, Luk = 15, Zeny = 1000, Hp = 100, MaxHp = 100,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        StatusNotify.Recalc(p, data, first: true);
        Assert.True(world.TryAddOnline(p));
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        return new Env(world, map, p);
    }

    /// <summary>Every number and flag of the status, the weapon parts included.</summary>
    private static Dictionary<string, object?> Values(StatusData s)
    {
        var all = new Dictionary<string, object?>();
        void Add(string prefix, object o)
        {
            foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (f.FieldType == typeof(int) || f.FieldType == typeof(bool)) all[prefix + f.Name] = f.GetValue(o);
        }
        Add("", s);
        Add("Rhw.", s.Rhw);
        Add("Lhw.", s.Lhw);
        return all;
    }

    private static List<string> Changed(Dictionary<string, object?> before, StatusData after) =>
        Values(after).Where(kv => !Equals(before[kv.Key], kv.Value)).Select(kv => kv.Key).ToList();

    [Fact]
    public void AWarpOnTheSameMapRecalculatesNothing()
    {
        var e = New();
        var before = Values(e.P.Status);
        var (hp, sp) = (e.P.Character.Hp, e.P.Character.Sp);
        e.Map.Actor.Post(() => EnterSequence.LoadEnd(e.P, e.World.Data, connectNew: false, changeMap: false));
        e.Map.Actor.Pump();
        Assert.Empty(Changed(before, e.P.Status));
        Assert.Equal((hp, sp), (e.P.Character.Hp, e.P.Character.Sp));
    }

    [Fact]
    public void AMapChangeRecalculatesNothingOnAPlainMap()
    {
        var e = New();
        var before = Values(e.P.Status);
        e.P.FleeMap = "test"; // MapServer.LoadEnd sets the map's FLEE penalty before EnterSequence.LoadEnd
        e.Map.Actor.Post(() => EnterSequence.LoadEnd(e.P, e.World.Data, connectNew: false, changeMap: true));
        e.Map.Actor.Pump();
        Assert.Empty(Changed(before, e.P.Status));
    }

    [Fact]
    public void AMapChangeOntoABattlegroundOnlyMovesTheFlee()
    {
        var e = New();
        var before = Values(e.P.Status);
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        e.P.FleeMap = "test";
        e.Map.Actor.Post(() => EnterSequence.LoadEnd(e.P, e.World.Data, connectNew: false, changeMap: true));
        e.Map.Actor.Pump();
        Assert.Equal(["Flee"], Changed(before, e.P.Status));
        var flee = (int)before["Flee"]!;
        Assert.Equal(flee - flee * 20 / 100, e.P.Status.Flee); // bg_flee_penalty 20 (battle.cpp:8662)
    }

    [Fact]
    public void TheFirstLoadEndFindsTheLoginCalculationUnchanged()
    {
        var e = New();
        var before = Values(e.P.Status);
        e.P.FleeMap = "test";
        e.Map.Actor.Post(() => EnterSequence.LoadEnd(e.P, e.World.Data, connectNew: true, changeMap: true));
        e.Map.Actor.Pump();
        Assert.Empty(Changed(before, e.P.Status));
    }
}
