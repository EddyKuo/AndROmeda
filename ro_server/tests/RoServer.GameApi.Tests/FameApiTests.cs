// Player.AddFame and Player.FameRank (pc_addfame, pc_famerank; rathena src/map/pc.cpp:1079-1131, commit 1c33058).
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class FameApiTests
{
    private const int JobBlacksmith = 10, SpFame = 59;

    [Fact]
    public void AddFameRaisesThePointsTellsTheClientAndRanksThePlayer()
    {
        using var w = new TestWorld();
        var smith = w.AddPlayer("FameSmith");
        smith.Character.Class = JobBlacksmith;
        var ctx = TestWorld.Npc(smith);

        Assert.Equal(0, w.Api.Player.FameRank(ctx).Value);
        Assert.True(w.Api.Player.AddFame(ctx, 25).Ok);
        Assert.Equal(25, w.Api.Player.ReadParam(ctx, smith.CharId, SpFame).Value);
        Assert.Equal(1, w.Api.Player.FameRank(ctx).Value);
        var sent = ((FakeClient)smith.Client).Sent;
        ZcUpdateRankingPoint up;
        lock (sent) up = sent.OfType<ZcUpdateRankingPoint>().Single();
        Assert.Equal((0, 25u, 25u), ((int)up.Type, up.Points, up.PointsTotal));

        // negative amounts take points, never below 0
        Assert.True(w.Api.Player.AddFame(ctx, -100).Ok);
        Assert.Equal(0, w.Api.Player.ReadParam(ctx, smith.CharId, SpFame).Value);
    }

    [Fact]
    public void AddFameRefusesAClassWithoutAFameList()
    {
        using var w = new TestWorld();
        var novice = w.AddPlayer("FameNovice");
        var ctx = TestWorld.Npc(novice);
        Assert.Equal(ResultCode.Unavailable, w.Api.Player.AddFame(ctx, 10).Code);
        Assert.Equal(0, w.Api.Player.ReadParam(ctx, novice.CharId, SpFame).Value);
        Assert.Equal(0, w.Api.Player.FameRank(ctx).Value);
        Assert.Equal(ResultCode.NotPermitted, w.Api.Player.AddFame(new CallContext(Caller.McpTool(McpLevel.Observe), novice.CharId), 10).Code);
    }
}
