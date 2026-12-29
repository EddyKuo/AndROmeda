// The loot search of a monster that picks items up (Units/MobSkills.cs LootSearch) takes the item rathena's
// mob_ai_sub_hard_lootsearch (mob.cpp:1412-1433, commit 1c33058) would take, however many lie there.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class LootSearchTests
{
    /// <summary>mob_ai_sub_hard_lootsearch as rathena has it: a path to every item, each better one replacing the last.</summary>
    private static Unit? Rathena(MapInstance map, Mob md, Unit? tbl, int searchType)
    {
        const int lootRange = 12;
        var range = tbl is null ? lootRange : Combat.Distance(md, tbl) - 1;
        if (range <= 0) return tbl;
        var targetId = md.TargetId;
        foreach (var bl in map.UnitsInRange(md.X, md.Y, range, mobs: false))
        {
            if (bl is not FloorItem || !Combat.PathSearchLong(map.Cells, md.X, md.Y, bl.X, bl.Y)) continue;
            if (!map.CanReachBl(md, bl, lootRange, false, out _, out _)) continue;
            if (tbl is null || (searchType != 0 && targetId > bl.Id)
                || (searchType == 0 && !Combat.CheckDistance(md, tbl, Combat.Distance(md, bl))))
            {
                tbl = bl;
                targetId = bl.Id;
            }
        }
        return tbl;
    }

    private static MapCells Walls(Random rnd) => TestData.Grid(Enumerable.Range(0, 40)
        .Select(y => new string([.. Enumerable.Range(0, 40).Select(x => rnd.Next(100) < 22 ? '#' : '.')])).ToArray());

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TakesTheItemRathenaTakes(int searchType)
    {
        var data = SkillData_.Data();
        Assert.True(data.Battle.Set("monster_loot_search_type", searchType.ToString()));
        int taken = 0, passedOver = 0;
        for (var seed = 1; seed <= 60; seed++)
        {
            var rnd = new Random(seed);
            var map = new MapInstance(Walls(rnd), new ManualClock(10_000)) { Data = data, Random = new SeededRandom(seed) };
            void Run(Action a) { map.Actor.Post(a); map.Actor.Pump(); }
            Run(() =>
            {
                for (var i = 0; i < rnd.Next(1, 120); i++)
                {
                    // the ids go up with each drop: a crowded spot has several on one cell
                    FloorItems.Add(map, data, new InventoryItem { NameId = 501, Amount = 1, Identify = true }, 1,
                        rnd.Next(6, 34), rnd.Next(6, 34), 0, 0, 0, 4, null, false, Dir.Center, 0);
                }
                for (var i = 0; i < 12; i++)
                {
                    int x = rnd.Next(8, 32), y = rnd.Next(8, 32);
                    if (!map.Cells.Walkable(x, y)) continue;
                    var mob = data.Mobs.Get("PORING")!;
                    var md = new Mob(130_100_000 + i, mob, null, mob.Name, -1, x, y);
                    map.Add(md);
                    var expected = Rathena(map, md, null, searchType);
                    var got = MobSkills.LootSearch(map, md, null, map.Now, true, md.Mode);
                    Assert.Same(expected, got);
                    if (got is null) continue;
                    Assert.Equal(got.Id, md.TargetId);
                    taken++;
                    var near = map.UnitsInRange(x, y, 12, mobs: false).OfType<FloorItem>();
                    if (searchType != 0 ? near.Any(f => f.Id < got.Id) : near.Any(f => Combat.Distance(md, f) < Combat.Distance(md, got))) passedOver++;
                    // one that has an item already looks for a nearer one (search type 0) or keeps it (1)
                    var far = map.UnitsInRange(x, y, 12, mobs: false).OfType<FloorItem>().MaxBy(f => Combat.Distance(md, f))!;
                    expected = searchType != 0 ? far : Rathena(map, md, far, 0);
                    Assert.Same(expected, MobSkills.LootSearch(map, md, far, map.Now, true, md.Mode));
                    if (expected != far) Assert.Equal(expected!.Id, md.TargetId);
                }
            });
        }
        Assert.True(taken > 300, $"only {taken} searches found an item");
        Assert.True(passedOver > 20, $"only {passedOver} searches had a better item behind a wall");
    }
}
