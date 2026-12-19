// The Instance group (PRD §5.4): permissions and a create / enter / destroy round on the Renewal instance_db.
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class InstanceApiTests
{
    // One letter per caller of PermissionTests.Callers (Y allowed, . denied).
    [Theory]
    [InlineData("Instance.Create",     "YYY.YY.YY")]
    [InlineData("Instance.Destroy",    "YYY.YY.YY")]
    [InlineData("Instance.Enter",      "YYY.YY.YY")]
    [InlineData("Instance.WarpAll",    "YYY.YY.YY")]
    [InlineData("Instance.OfNpc",      "YYYYYYYYY")]
    [InlineData("Instance.OfSubject",  "YYYYYYYYY")]
    [InlineData("Instance.MapName",    "YYYYYYYYY")]
    [InlineData("Instance.NpcName",    "YYYYYYYYY")]
    [InlineData("Instance.CheckParty", "YYYYYYYYY")]
    [InlineData("Instance.CheckGuild", "YYYYYYYYY")]
    [InlineData("Instance.CheckClan",  "YYYYYYYYY")]
    [InlineData("Instance.Info",       "YYYYYYYYY")]
    [InlineData("Instance.LiveInfo",   "YYYYYYYYY")]
    [InlineData("Instance.List",       "YYYYYYYYY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    /// <summary>A job queued behind everything already posted to the map's actor has run: what was queued before is done.</summary>
    private static void Drain(Core.World.MapInstance m) => Assert.True(m.Actor.Ask(() => 0).Wait(TimeSpan.FromMinutes(1)), $"map {m.Name} stuck");

    [Fact]
    public void InfoReadsInstanceDb()
    {
        using var w = new TestWorld();
        var r = w.Api.Instance.Info(new CallContext(Caller.System), "Endless Tower");
        Assert.True(r.Ok);
        Assert.Equal(1, r.Value!.Id);
        Assert.Equal(14400, r.Value.TimeLimit);
        Assert.Equal(("1@tower", 50, 355), (r.Value.EnterMap, r.Value.EnterX, r.Value.EnterY));
        Assert.Equal(5, r.Value.AdditionalMaps.Count);
        Assert.Equal(ResultCode.NotFound, w.Api.Instance.Info(new CallContext(Caller.System), "No Such").Code);
    }

    [Fact]
    public void CreateEnterAndDestroyACharacterInstance()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("InstanceTester");
        var ctx = TestWorld.Npc(p);

        Assert.Equal(-1, w.Api.Instance.Create(ctx, "No Such Dungeon", InstanceMode.Char, 0).Value);
        var created = w.Api.Instance.Create(ctx, "Endless Tower", InstanceMode.Char, 0); // owner 0: the subject
        Assert.True(created.Ok, created.Code.ToString());
        var id = created.Value;
        Assert.Equal(id, w.Api.Instance.OfSubject(ctx, InstanceMode.Char).Value);
        Assert.Equal(-3, w.Api.Instance.Create(ctx, "Endless Tower", InstanceMode.Char, 0).Value);

        var live = w.Api.Instance.LiveInfo(ctx, id).Value!;
        Assert.Equal(("Endless Tower", InstanceMode.Char, p.CharId, true), (live.Name, live.Mode, live.OwnerId, live.Busy));
        Assert.Equal(6, live.Maps.Count);
        Assert.Equal("1@tower", live.Maps[0].SourceMap);
        var map = w.Api.Instance.MapName(ctx, "1@tower", id).Value!;
        Assert.Equal(live.Maps[0].Map, map);
        Assert.Matches("^[0-9]{4}#[0-9]{6}$", map);
        Assert.Equal([id], w.Api.Instance.List(ctx, "1@tower", null).Value!);

        var npc = w.World.Npcs.All.FirstOrDefault(n => n.MapName == map);
        if (npc is not null) Assert.Equal(id, w.Api.Instance.OfNpc(ctx, npc.Id).Value);

        Assert.Equal(InstanceEnterResult.Ok, w.Api.Instance.Enter(ctx, "Endless Tower", -1, -1, id).Value);
        // Enter queued pc_setpos on prontera's actor before it returned: once that queue is drained the warp is done
        // (no wall-clock wait: under load a fixed 5 s poll failed now and then)
        Drain(w.World.Map("prontera")!);
        Assert.Equal(map, p.PendingMap?.Name ?? p.Map?.Name);
        Assert.Equal((50, 355), (p.X, p.Y));
        Assert.Equal(1, w.Api.Instance.LiveInfo(ctx, id).Value!.Players);

        // Destroy posts OnInstanceDestroy + the kick-out warps to each instance map, then map_delinstancemap (MapRemoved)
        // behind them on the same queue: when all six maps are removed, the warp back has run
        using var removed = new CountdownEvent(live.Maps.Count);
        w.World.Instances.MapRemoved += _ => removed.Signal();
        Assert.True(w.Api.Instance.Destroy(ctx, id).Ok);
        Assert.True(removed.Wait(TimeSpan.FromMinutes(1)), "instance maps not removed");
        Assert.False(w.World.HasMap(map));
        Assert.Equal("prontera", p.PendingMap?.Name ?? p.Map?.Name); // back to the save point
        Assert.Equal(ResultCode.NotFound, w.Api.Instance.LiveInfo(ctx, id).Code);
        Assert.False(w.Api.Instance.Destroy(ctx, id).Ok);
    }

    [Fact]
    public void ObserversCannotCreate()
    {
        using var w = new TestWorld();
        var r = w.Api.Instance.Create(new CallContext(Caller.McpTool(McpLevel.Observe)), "Endless Tower", InstanceMode.None, 0);
        Assert.Equal(ResultCode.NotPermitted, r.Code);
    }
}
