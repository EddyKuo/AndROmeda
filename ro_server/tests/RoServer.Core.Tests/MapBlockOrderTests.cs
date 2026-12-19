// rathena's map block order (World/MapInstance.Blocks.cs). Each expected order below is worked out by hand from
// upstream/rathena/src/map/map.cpp (commit 1c33058): BLOCK_SIZE 8 (120); map_addblock puts a unit at the head of its
// block's list, monsters in block_mob (442-451); map_moveblock re-adds only when the block changes (524, 557-565);
// map_foreachinrange / foreachinallarea collect all non-monster blocks first, then the monster blocks, by rows of blocks
// (744-773, 868-894); map_foreachinmap walks every block the same way (1615-1625); map_foreachinmovearea walks the
// blocks once, a block's non-monster list then its monster list (1126-1146, 1153-1180).
// On the 60x60 test map bxs = 8, so the block of (x, y) is x/8 + (y/8)*8.
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MapBlockOrderTests
{
    private static Player NewPlayer(int aid, int x, int y, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow { CharId = aid - 1850000, AccountId = aid, Name = "P" + aid, LastMap = "test", LastX = (short)x, LastY = (short)y };
        return new Player(client, aid, 0, row);
    }

    private static Player NewPlayer(int aid, int x, int y) => NewPlayer(aid, x, y, out _);

    private static Mob NewMob(int id, int x, int y)
    {
        var data = TestData.Mobs.Get("PORING")!;
        return new Mob(id, data, null, data.Name, -1, x, y);
    }

    private static Npc NewNpc(int id, int x, int y) => new(new NpcSpawn
    {
        Subtype = NpcSubtype.Script, Map = "test", X = x, Y = y, Name = System.Text.Encoding.Latin1.GetBytes("n" + id),
        ExName = "n" + id, Class = 111,
    }, id);

    private static (MapInstance Map, ManualClock Clock) NewMap()
    {
        var clock = new ManualClock(10_000);
        var rows = Enumerable.Repeat(new string('.', 60), 60).ToArray();
        return (new MapInstance(TestData.Grid(rows), clock) { Data = TestData.Data() }, clock);
    }

    private static T OnActor<T>(MapInstance map, Func<T> f)
    {
        T r = default!;
        map.Actor.Post(() => r = f());
        map.Actor.Pump();
        return r;
    }

    private static void OnActor(MapInstance map, Action a) => OnActor(map, () => { a(); return 0; });

    private static int[] Ids(IEnumerable<Unit> units) => [.. units.Select(u => u.Id)];

    [Fact]
    public void AreaSearchesGoNonMonstersFirstThenMonstersBlockByBlockNewestFirst()
    {
        var (map, _) = NewMap();
        var p1 = NewPlayer(2000001, 20, 20); // block 18
        var n1 = NewNpc(100001, 21, 21); // block 18
        var m1 = NewMob(300001, 20, 20); // block_mob 18
        var p2 = NewPlayer(2000002, 12, 20); // block 17
        var m2 = NewMob(300002, 5, 5); // block_mob 0, outside [6, 34]
        var n2 = NewNpc(100002, 30, 10); // block 11
        var m3 = NewMob(300003, 22, 17); // block_mob 18
        OnActor(map, () => { foreach (var u in new Unit[] { p1, n1, m1, p2, m2, n2, m3 }) map.Add(u); });

        // non-monsters: block 11 (n2), 17 (p2), 18 (n1 added after p1, so first); monsters: block 18 (m3, then m1)
        Assert.Equal(Ids([n2, p2, n1, p1, m3, m1]), OnActor(map, () => Ids(map.UnitsInRange(20, 20, 14))));
        Assert.Equal(Ids([n2, p2, n1, p1, m3, m1]), OnActor(map, () => Ids(map.InSight(20, 20))));
        Assert.Equal(Ids([n2, p2, n1, m3, m1]), OnActor(map, () => Ids(map.InSight(20, 20, p1))));

        // map_moveblock into block 17: p1 goes to its head
        OnActor(map, () => map.MoveBlock(p1, 15, 20));
        Assert.Equal(Ids([n2, p1, p2, n1, m3, m1]), OnActor(map, () => Ids(map.UnitsInRange(20, 20, 14))));
        // inside the same block nothing moves in the list
        OnActor(map, () => map.MoveBlock(n1, 23, 23));
        OnActor(map, () => map.MoveBlock(p2, 13, 22));
        Assert.Equal(Ids([n2, p1, p2, n1, m3, m1]), OnActor(map, () => Ids(map.UnitsInRange(20, 20, 14))));
        // map_delblock + map_addblock (a warp on the same block): back at the head
        OnActor(map, () => { map.Remove(p2, VanishType.Teleport); map.Add(p2); });
        Assert.Equal(Ids([n2, p2, p1, n1, m3, m1]), OnActor(map, () => Ids(map.UnitsInRange(20, 20, 14))));

        // map_foreachinmap: every non-monster block, then every monster block (m2 in block_mob 0 comes first there)
        Assert.Equal(Ids([n2, p2, p1, n1, m2, m3, m1]), OnActor(map, () => Ids(map.Units)));
        Assert.Equal(Ids([p2, p1]), OnActor(map, () => Ids(map.Players)));
        Assert.Equal(Ids([m3, m1]), OnActor(map, () => Ids(map.UnitsInRange(20, 20, 14, others: false))));
        Assert.Equal(Ids([m2]), OnActor(map, () => Ids(map.UnitsInArea(0, 0, 7, 7))));
    }

    [Fact]
    public void ADiagonalMoveIntoAnotherBlockAndBackKeepsTheHeadRule()
    {
        var (map, _) = NewMap();
        var a = NewPlayer(2000001, 7, 7); // block 0
        var b = NewPlayer(2000002, 6, 6); // block 0, head
        var c = NewPlayer(2000003, 9, 9); // block 9
        OnActor(map, () => { map.Add(a); map.Add(b); map.Add(c); });
        Assert.Equal(Ids([b, a, c]), OnActor(map, () => Ids(map.Units)));
        OnActor(map, () => map.MoveBlock(a, 8, 8)); // 0 -> 9, head of 9
        Assert.Equal(Ids([b, a, c]), OnActor(map, () => Ids(map.Units)));
        OnActor(map, () => map.MoveBlock(c, 1, 1)); // 9 -> 0, head of 0
        Assert.Equal(Ids([c, b, a]), OnActor(map, () => Ids(map.Units)));
        OnActor(map, () => map.MoveBlock(a, 7, 7)); // 9 -> 0, head of 0
        Assert.Equal(Ids([a, c, b]), OnActor(map, () => Ids(map.Units)));
        OnActor(map, () => map.Remove(c, VanishType.OutOfSight)); // map_delblock from the middle
        Assert.Equal(Ids([a, b]), OnActor(map, () => Ids(map.Units)));
        OnActor(map, () => map.Remove(a, VanishType.OutOfSight)); // and from the head
        Assert.Equal(Ids([b]), OnActor(map, () => Ids(map.Units)));
    }

    [Fact]
    public void AWalkingPlayerLosesSightOfEveryoneFirstThenSeesTheNewOnesInMoveAreaOrder()
    {
        // unit_walktoxy_timer (unit.cpp:620-632): map_foreachinmovearea(clif_outsight) from the old cell, map_moveblock,
        // map_foreachinmovearea(clif_insight) from the new one. A walks one cell east, from (20,30) to (21,30).
        var (map, clock) = NewMap();
        var a = NewPlayer(2000001, 20, 30, out var ca);
        var b = NewPlayer(2000002, 6, 25); // x 6 leaves sight; block 24
        var cm = NewMob(300001, 6, 35); // block_mob 32
        var f = NewPlayer(2000003, 6, 40); // block 40
        var d = NewPlayer(2000004, 35, 28); // x 35 comes into sight; block 28
        var em = NewMob(300002, 35, 20); // block_mob 20
        var g = NewPlayer(2000005, 35, 18); // block 20
        OnActor(map, () => { foreach (var u in new Unit[] { d, b, g, a, em, cm, f }) map.Add(u); });
        ca.Clear();
        OnActor(map, () => Assert.True(map.WalkTo(a, 21, 30)));
        for (var i = 0; i < 3; i++)
        {
            clock.Advance(100);
            map.Actor.Pump();
        }
        Assert.Equal((21, 30), (a.X, a.Y));
        var seen = ca.Sent.Select(p => p switch
        {
            ZcNotifyVanish v => "-" + v.Gid,
            ZcNotifyStandentry s => "+" + s.Aid,
            ZcNotifyMoveentry m => "+" + m.Aid,
            _ => null,
        }).OfType<string>().ToList();
        // outsight strip x = 6, blocks by 2..5 of column 0: 24 (b), 32 (monster cm), 40 (f): one walk, each block's
        // normal list then its monster list (a two-pass area search would give b, f, cm)
        // insight strip x = 35, column 4: block 20 (g, then monster em), block 28 (d)
        Assert.Equal(["-2000002", "-300001", "-2000003", "+2000005", "+300002", "+2000004"], seen);
    }
}
