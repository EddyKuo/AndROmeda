// movenpc on a map that is not loaded yet (Units/ScriptUnits.Items.cs MoveNpc, World/MapInstance.Npcs.cs PlaceNpcs).
// rathena has every map loaded when scripts run, so npc_movenpc's map_moveblock files the NPC at the head of its new block
// at once when the block changes, and leaves it where it is inside the same block (upstream/rathena/src/map/map.cpp:518-565,
// commit 1c33058); the NPCs parsed before went in at the head in load order (map_addblock, map.cpp:442-451).
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class UnloadedMoveNpcBlockTests
{
    private static Npc Add(TestWorld w, string name, int x, int y) => w.World.AddNpc(new NpcSpawn
    {
        Subtype = NpcSubtype.Script, Map = "prontera", X = x, Y = y, Name = System.Text.Encoding.Latin1.GetBytes(name),
        ExName = name, Class = 111,
    });

    [Fact]
    public async Task AnNpcMovedIntoAnotherBlockBeforeItsMapLoadsHeadsThatBlock()
    {
        using var w = new TestWorld();
        Assert.Null(w.World.LoadedMap("prontera"));
        // loaded F, A, D, E; F, D and E in block (20, 22), A in (18, 22): rathena's list of (20, 22) is E, D, F
        var f = Add(w, "BlkF#mv", 163, 177);
        var a = Add(w, "BlkA#mv", 150, 178);
        var d = Add(w, "BlkD#mv", 161, 179);
        var e = Add(w, "BlkE#mv", 165, 181);
        var ctx = new CallContext(Caller.Npc(1), 0, 0);
        Assert.True(w.Api.Unit.MoveNpc(ctx, "BlkF#mv", 164, 180, -1).Ok); // the same block: stays behind D
        Assert.True(w.Api.Unit.MoveNpc(ctx, "BlkA#mv", 162, 182, -1).Ok); // into (20, 22): its head
        Assert.Null(w.World.LoadedMap("prontera"));
        var map = w.World.Map("prontera")!;
        var ids = await map.Actor.Ask(() => map.UnitsInRange(160, 180, 8).Select(u => u.Id).ToList());
        Assert.Equal([a.Id, e.Id, d.Id, f.Id], ids.Where(id => id == a.Id || id == d.Id || id == e.Id || id == f.Id));
        Assert.Equal((162, 182), (a.X, a.Y));
    }

    // order46: an NPC loaded into that block after the move (npc files of the map loaded later, e.g. @loadnpc) was
    // filed by map_addblock after the move in rathena, so it heads the block before the moved one (map.cpp:442-451).
    [Fact]
    public async Task AnNpcLoadedAfterTheMoveGoesBeforeTheMovedOne()
    {
        using var w = new TestWorld();
        var f = Add(w, "BlkF#mv2", 163, 177);
        var a = Add(w, "BlkA#mv2", 150, 178);
        var ctx = new CallContext(Caller.Npc(1), 0, 0);
        Assert.True(w.Api.Unit.MoveNpc(ctx, "BlkA#mv2", 162, 182, -1).Ok); // into (20, 22): its head
        var g = Add(w, "BlkG#mv2", 166, 183); // loaded after the move: the head now
        Assert.Null(w.World.LoadedMap("prontera"));
        var map = w.World.Map("prontera")!;
        var ids = await map.Actor.Ask(() => map.UnitsInRange(160, 180, 8).Select(u => u.Id).ToList());
        Assert.Equal([g.Id, a.Id, f.Id], ids.Where(id => id == a.Id || id == f.Id || id == g.Id));
    }
}
