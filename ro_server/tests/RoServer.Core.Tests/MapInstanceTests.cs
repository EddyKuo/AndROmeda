using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class FakeClient : IClient
{
    public List<IPacket> Sent { get; } = [];
    public bool Disconnected { get; private set; }
    public void Send(IPacket packet) { lock (Sent) Sent.Add(packet); }
    public void Disconnect() => Disconnected = true;
    public IEnumerable<T> Of<T>() { lock (Sent) return Sent.OfType<T>().ToList(); }
    public void Clear() { lock (Sent) Sent.Clear(); }
}

public sealed class MapInstanceTests
{
    private static Player NewPlayer(int aid, string name, int x, int y, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow { CharId = aid - 1850000, AccountId = aid, Name = name, LastMap = "test", LastX = (short)x, LastY = (short)y };
        return new Player(client, aid, 0, row);
    }

    private static (MapInstance Map, ManualClock Clock) NewMap()
    {
        var clock = new ManualClock(10_000);
        var rows = Enumerable.Repeat(new string('.', 60), 60).ToArray();
        return (new MapInstance(TestData.Grid(rows), clock), clock);
    }

    private static void OnActor(MapInstance map, Action a)
    {
        map.Actor.Post(a);
        map.Actor.Pump();
    }

    [Fact]
    public void PlayersInRangeSeeEachOtherAndOthersDoNot()
    {
        var (map, _) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out var ca);
        var b = NewPlayer(2000001, "B", 20, 20, out var cb);
        var c = NewPlayer(2000002, "C", 40, 40, out var cc);
        OnActor(map, () => { map.Add(a); map.Add(b); map.Add(c); });
        Assert.Single(cb.Of<ZcNotifyStandentry>(), p => p.Aid == 2000000); // B, arriving, is shown A standing
        Assert.Empty(cc.Of<ZcNotifyNewentry>()); // C is 20 cells away from B and 30 from A
        Assert.Empty(cc.Of<ZcNotifyStandentry>());
        Assert.Contains(ca.Of<ZcNotifyNewentry>(), p => p.Aid == 2000001); // A saw B arrive
    }

    [Fact]
    public void ALoadingPlayerIsShownOthersInBlockOrderNewestFirst()
    {
        // clif_getareachar through map_foreachinallarea (map.cpp:869-895): blocks of 8 cells row by row, each block's
        // units newest first (map_addblock, map.cpp:448-451). Live batch 43: three players on one cell of a battleground
        // got the ZC_BATTLEFIELD_NOTIFY_CAMPINFO of the others in the reverse of the order they had arrived.
        var (map, clock) = NewMap();
        var a = NewPlayer(2000000, "A", 20, 20, out _);
        var b = NewPlayer(2000001, "B", 20, 20, out _);
        var c = NewPlayer(2000002, "C", 12, 20, out _); // the block left of A and B's
        var d = NewPlayer(2000003, "D", 20, 12, out _); // the block above
        var e = NewPlayer(2000004, "E", 20, 20, out var ce);
        OnActor(map, () => { map.Add(a); map.Add(b); map.Add(c); map.Add(d); });
        OnActor(map, () => map.Add(e));
        Assert.Equal([2000003u, 2000002u, 2000001u, 2000000u], ce.Of<ZcNotifyStandentry>().Select(p => p.Aid));

        // walking into another block puts the unit at the head of that block's list (map_moveblock)
        var f = NewPlayer(2000005, "F", 30, 20, out _);
        OnActor(map, () => map.Add(f));
        OnActor(map, () => { map.Remove(e, VanishType.Teleport); Assert.True(map.WalkTo(f, 23, 20)); }); // block 24..31 -> 16..23
        for (var i = 0; i < 10; i++)
        {
            clock.Advance(200);
            map.Actor.Pump();
        }
        Assert.Equal((23, 20), (f.X, f.Y));
        ce.Clear();
        OnActor(map, () => map.Add(e));
        Assert.Equal([2000003u, 2000002u, 2000005u, 2000001u, 2000000u], ce.Of<ZcNotifyStandentry>().Select(p => p.Aid));
    }

    [Fact]
    public void WalkingTakes150MsPerCellAndDiagonalsLonger()
    {
        var (map, clock) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out var ca);
        OnActor(map, () => { map.Add(a); Assert.True(map.WalkTo(a, 12, 11)); });
        var move = Assert.Single(ca.Of<ZcNotifyPlayermove>());
        Assert.Equal(new Pos2(10, 10, 12, 11, 8, 8), move.MoveData);
        Assert.Equal(10_000u, move.MoveStartTime);
        // First step is diagonal: 150 * 14 / 10 = 210 ms.
        clock.Advance(209); map.Actor.Pump();
        Assert.Equal((10, 10), (a.X, a.Y));
        clock.Advance(1); map.Actor.Pump();
        Assert.Equal((11, 11), (a.X, a.Y));
        clock.Advance(150); map.Actor.Pump();
        Assert.Equal((12, 11), (a.X, a.Y));
        Assert.False(a.IsWalking);
    }

    [Fact]
    public void OnlookersGetMoveEntryAndVanishWhenTheWalkerLeavesSight()
    {
        var (map, clock) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out _);
        var b = NewPlayer(2000001, "B", 10, 24, out var cb);
        OnActor(map, () => { map.Add(a); map.Add(b); });
        cb.Clear();
        // A walks south-to-north away... A at y=10 sees B at y=24 (distance 14). Walk A to y=9: out of sight.
        OnActor(map, () => map.WalkTo(a, 10, 9));
        Assert.Single(cb.Of<ZcNotifyMoveentry>(), p => p.Aid == 2000000);
        clock.Advance(150); map.Actor.Pump();
        var vanish = Assert.Single(cb.Of<ZcNotifyVanish>());
        Assert.Equal((2000000u, (byte)VanishType.OutOfSight), (vanish.Gid, vanish.Type));
    }

    [Fact]
    public void NewTargetWhileWalkingIsTakenAtTheNextCell()
    {
        var (map, clock) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out var ca);
        OnActor(map, () => { map.Add(a); map.WalkTo(a, 20, 10); });
        clock.Advance(150); map.Actor.Pump();
        OnActor(map, () => map.WalkTo(a, 11, 15));
        Assert.Equal((11, 10), (a.X, a.Y)); // no jump before the step finishes
        clock.Advance(150); map.Actor.Pump();
        Assert.Equal((12, 10), (a.X, a.Y));
        Assert.Equal(2, ca.Of<ZcNotifyPlayermove>().Count()); // re-planned from (12,10)
        for (var i = 0; i < 10; i++) { clock.Advance(210); map.Actor.Pump(); }
        Assert.Equal((11, 15), (a.X, a.Y));
    }

    [Fact]
    public void RemovingAPlayerTellsOthers()
    {
        var (map, _) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out _);
        var b = NewPlayer(2000001, "B", 12, 12, out var cb);
        OnActor(map, () => { map.Add(a); map.Add(b); });
        OnActor(map, () => map.Remove(a, VanishType.Retired));
        var v = Assert.Single(cb.Of<ZcNotifyVanish>());
        Assert.Equal((byte)VanishType.Retired, v.Type);
        Assert.Null(a.Map);
    }

    [Fact]
    public void MapStateCannotBeTouchedOffTheActor()
    {
        var (map, _) = NewMap();
        var a = NewPlayer(2000000, "A", 10, 10, out _);
        Assert.Throws<InvalidOperationException>(() => map.Add(a));
        Assert.Throws<InvalidOperationException>(() => map.WalkTo(a, 1, 1));
    }
}
