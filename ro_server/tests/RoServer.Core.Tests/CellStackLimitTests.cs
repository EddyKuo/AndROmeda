// official_cell_stack_limit (default 1), live batch 46 item 209: rathena's guild master walked onto the cell of a member
// and was moved on one cell (ZC_NOTIFY_PLAYERMOVE 133,190 -> 134,191); ro_server stayed. Expected values follow rathena
// (commit 1c33058): unit.cpp:765-779 (unit_walktoxy_timer at the end of a path), 841-905 (unit_walktoxy flag 8),
// map.cpp map_nearby_freecell (two direction orders, one picked with rnd) and map_count_oncell (flag 1: standing units
// only), clif.cpp:11401-11404 (a move one cell west onto an occupied cell is ignored).
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class CellStackLimitTests
{
    private sealed class Fixed(int value) : IRandom
    {
        public int Next(int maxExclusive) => value % maxExclusive;
        public int Between(int min, int max) => min + value % (max - min + 1);
    }

    [Theory]
    [InlineData(0, 14, 11)] // DIR_NORTHEAST first
    [InlineData(1, 12, 9)]  // DIR_SOUTHWEST first
    public void AWalkThatEndsOnAStandingPlayersCellGoesOnToAFreeNeighbour(int order, int x, int y)
    {
        var env = new SkillEnv();
        env.Map.Random = new Fixed(order);
        var p = env.AddPlayer(10, 10, out var client);
        env.AddPlayer(13, 10, out _);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 13, 10)));
        env.Advance(3000);
        Assert.Equal((x, y), (p.X, p.Y));
        var moves = client.Of<ZcNotifyPlayermove>().Select(m => (m.MoveData.X0, m.MoveData.Y0, m.MoveData.X1, m.MoveData.Y1)).ToList();
        Assert.Equal([((ushort)10, (ushort)10, (ushort)13, (ushort)10), ((ushort)13, (ushort)10, (ushort)x, (ushort)y)], moves);
    }

    [Fact]
    public void AWalkThatEndsOnAFreeCellStays()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.AddPlayer(14, 10, out _);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 13, 10)));
        env.Advance(3000);
        Assert.Equal((13, 10), (p.X, p.Y));
        Assert.Single(client.Of<ZcNotifyPlayermove>());
    }

    [Fact]
    public void AStepWestOntoAnOccupiedCellIsIgnored()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.AddPlayer(9, 10, out _);
        Assert.True(env.Run(() => env.Map.WestStepBlocked(p, 9, 10)));
        Assert.False(env.Run(() => env.Map.WestStepBlocked(p, 11, 10))); // east: not this rule
        Assert.False(env.Run(() => env.Map.WestStepBlocked(p, 8, 10)));  // two cells west
    }
}
