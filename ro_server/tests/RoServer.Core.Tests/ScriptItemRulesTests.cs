// Units/ScriptUnits.Items.cs: isequipped, getequipcardid, getiteminfo's sub type and drop chance, savepoint, the
// per-map setcell layer and itemdb_searchname. Expected values follow rathena src/map/script.cpp, itemdb.cpp and
// mob.cpp (commit 1c33058).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ScriptItemRulesTests
{
    private sealed class NoClient : IClient { public void Send(IPacket p) { } public void Disconnect() { } }

    private const int Knife = 1201, CottonShirt = 2302, PoringCard = 4001, Jellopy = 909, RedPotion = 501;

    private static Player Novice(params InventoryItem[] items)
    {
        var row = new CharacterRow { Class = 0, BaseLevel = 1, JobLevel = 1 };
        var p = new Player(new NoClient(), 1, 0, row);
        var i = 0;
        foreach (var it in items) { it.Index = i++; p.Inventory.Add(it); }
        return p;
    }

    /// <summary>TestData.Data with prontera from the map cache.</summary>
    private static GameData WithProntera() => new()
    {
        Items = TestData.Items, Maps = new Dictionary<string, MapCells> { ["prontera"] = TestData.Maps["prontera"] }, Jobs = TestData.Jobs,
        Refine = TestData.Refine, Battle = TestData.Battle, Status = TestData.Status, Mobs = TestData.Mobs,
    };

    private static InventoryItem Worn(int id, EquipPos pos, params int[] cards) =>
        new() { NameId = id, Amount = 1, Equip = (uint)pos, Cards = [.. cards, .. new int[4 - cards.Length]] };

    [Fact]
    public void IsequippedCountsEachCardSlotOnceUntilTheNextCalculation()
    {
        var data = TestData.Data();
        var p = Novice(Worn(Knife, EquipPos.HandR, PoringCard, PoringCard), Worn(CottonShirt, EquipPos.Armor));
        Assert.Equal(1, ScriptUnits.IsEquipped(p, data, [Knife, CottonShirt]));
        Assert.Equal(0, ScriptUnits.IsEquipped(p, data, [Knife, 1202]));
        Assert.Equal(-1, ScriptUnits.IsEquipped(p, data, [0]));

        Assert.Equal(0, ScriptUnits.IsEquipped(p, data, [PoringCard, PoringCard, PoringCard])); // only two slots
        Assert.Equal(0u, p.Status.Bonus.SetItemHash2); // a failed check puts the hashes back
        Assert.Equal(1, ScriptUnits.IsEquipped(p, data, [PoringCard, PoringCard]));
        Assert.Equal((1u << 16) | (1u << 17), p.Status.Bonus.SetItemHash2); // EQI_HAND_R 9: (9-5)*4 + slot
        Assert.Equal(0, ScriptUnits.IsEquipped(p, data, [PoringCard])); // both slots are used by the first set

        p.Status = new StatusData(); // status_calc_pc clears sd->bonus
        Assert.Equal(1, ScriptUnits.IsEquipped(p, data, [PoringCard]));
    }

    [Fact]
    public void EquipcardidReadsTheSlotOfTheWornItem()
    {
        var p = Novice(Worn(Knife, EquipPos.HandR, 0, PoringCard));
        Assert.Equal(PoringCard, ScriptUnits.EquipCard(p, EquipSlots.HandR, 1));
        Assert.Equal(0, ScriptUnits.EquipCard(p, EquipSlots.HandR, 4)); // slot out of range
        Assert.Equal(0, ScriptUnits.EquipCard(p, EquipSlots.Armor, 0)); // nothing worn
        Assert.Equal(0, ScriptUnits.EquipCard(p, 99, 0));
    }

    [Fact]
    public void SubTypeAndMaxChanceFollowTheItemAndMobDatabases()
    {
        var world = new GameWorld(TestData.Data(), new ManualClock(10_000)) { SpawnMobs = false, RunActors = false };
        var data = world.Data;
        Assert.Equal(1, ScriptUnits.SubType(data.Items.Get(Knife)!, data)); // W_DAGGER
        Assert.Equal(1, ScriptUnits.SubType(data.Items.Get(1750)!, data)); // Arrow: AMMO_ARROW
        Assert.Equal(0, ScriptUnits.SubType(data.Items.Get(PoringCard)!, data)); // CARD_NORMAL
        // Jellopy: the largest adjusted drop rate of any monster (Poring drops it at 70.00% in db/re/mob_db.yml)
        var expected = data.Mobs.All.SelectMany(m => m.Drops.Where(d => d.ItemId == Jellopy).Select(d =>
            MobRewards.AdjustedDropRate(m, d, data.Items.Get(Jellopy)!, data.Battle))).Max();
        Assert.Equal(expected, ScriptUnits.MaxChance(world, Jellopy));
        Assert.True(expected >= 7000);
        Assert.Equal(0, ScriptUnits.MaxChance(world, 999999));
    }

    [Fact]
    public void SavepointNeedsAWalkableCell()
    {
        var world = new GameWorld(WithProntera(), new ManualClock(10_000)) { SpawnMobs = false, RunActors = false };
        var p = Novice();
        var rnd = new SeededRandom(1);
        Assert.True(ScriptUnits.SavePoint(world, p, "prontera", 156, 191, -1, -1, rnd));
        Assert.Equal(("prontera", 156, 191), (p.Character.SaveMap, (int)p.Character.SaveX, (int)p.Character.SaveY));
        Assert.False(ScriptUnits.SavePoint(world, p, "prontera", 0, 0, -1, -1, rnd)); // the map edge is not walkable
        Assert.True(ScriptUnits.SavePoint(world, p, "prontera", 156, 191, 2, 2, rnd));
        Assert.InRange(p.Character.SaveX, 154, 158);
        Assert.InRange(p.Character.SaveY, 189, 193);
    }

    [Fact]
    public void UnitWarpChecksTheMapFlagsAndTheTargetCell()
    {
        var world = new GameWorld(WithProntera(), new ManualClock(10_000)) { SpawnMobs = false, RunActors = false };
        var map = world.Map("prontera")!;
        var rnd = new SeededRandom(3);
        var p = Novice();
        var md = new Mob(110_000_200, TestData.Mobs.Get(1002)!, null, "Poring", 1, 150, 180);
        var nd = new Npc(new NpcSpawn { Subtype = NpcSubtype.Script, Class = 100, Map = "prontera", X = 150, Y = 180, Name = "W"u8.ToArray(), ExName = "W#t" }, 110_000_201);
        Assert.Equal(new ScriptUnits.WarpPlan(0, 156, 191), ScriptUnits.PlanWarp(world, p, map, map, 156, 191, rnd));
        // a cell that cannot be walked on: one within 4 cells for players and monsters, the cell itself for NPCs
        var moved = ScriptUnits.PlanWarp(world, md, map, map, 0, 0, rnd);
        Assert.Equal(2, moved.Code); // the map corner has no walkable cell within 4 (x, y back to the corner)
        Assert.Equal((0, 0), (moved.X, moved.Y));
        Assert.Equal(new ScriptUnits.WarpPlan(0, 0, 0), ScriptUnits.PlanWarp(world, nd, map, map, 0, 0, rnd));
        var random = ScriptUnits.PlanWarp(world, p, map, map, -1, -1, rnd); // map-wide, away from the 15-cell edge
        Assert.Equal(0, random.Code);
        Assert.True(map.Cells.Walkable(random.X, random.Y));
        Assert.InRange(random.X, 15, map.Cells.Width - 16);

        world.MapFlags.Values[("prontera", 1)] = 1; // MF_NOTELEPORT stops players only
        Assert.Equal(1, ScriptUnits.PlanWarp(world, p, map, map, 156, 191, rnd).Code);
        Assert.Equal(0, ScriptUnits.PlanWarp(world, md, map, map, 156, 191, rnd).Code);
        world.MapFlags.Values[("prontera", 49)] = 1; // MF_MONSTER_NOTELEPORT stops monsters without a master
        Assert.Equal(1, ScriptUnits.PlanWarp(world, md, map, map, 156, 191, rnd).Code);
    }

    [Fact]
    public void SetcellOnOneWorldDoesNotReachAnotherOrTheMapCache()
    {
        var a = new GameWorld(WithProntera(), new ManualClock(10_000)) { SpawnMobs = false, RunActors = false };
        var b = new GameWorld(WithProntera(), new ManualClock(10_000)) { SpawnMobs = false, RunActors = false };
        var map = a.Map("prontera")!;
        Assert.True(map.Cells.Walkable(156, 191));
        ScriptUnits.SetCell(map.Cells, 156, 191, 156, 191, MapCells.CellWalkable, false);
        Assert.False(a.Cells("prontera")!.Walkable(156, 191));
        Assert.True(b.Map("prontera")!.Cells.Walkable(156, 191));
        Assert.True(TestData.Maps["prontera"].Walkable(156, 191));
    }

    [Fact]
    public void SearchnameFindsAegisThenEnglishNames()
    {
        Assert.Equal(RedPotion, TestData.Items.SearchName("Red_Potion")?.Id);
        Assert.Equal(RedPotion, TestData.Items.SearchName("red potion")?.Id);
        Assert.Null(TestData.Items.SearchName("No Such Item"));
    }
}
