using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class PathSearchTests
{
    private static (int X, int Y) Walk(int x, int y, IEnumerable<Dir> path)
    {
        foreach (var d in path)
        {
            x += PathSearchPort.DirX[(int)d];
            y += PathSearchPort.DirY[(int)d];
        }
        return (x, y);
    }

    [Fact]
    public void StraightAndDiagonalPathsReachTheTarget()
    {
        var map = TestData.Grid(
            "..........",
            "..........",
            "..........",
            "..........",
            "..........");
        var path = PathSearchPort.Search(map, 0, 0, 4, 2)!;
        Assert.Equal((4, 2), Walk(0, 0, path));
        Assert.Equal(4, path.Count); // two diagonal, two straight
        Assert.Equal(2, path.Count(PathSearchPort.IsDiagonal));
    }

    [Fact]
    public void WalksAroundWallsWithoutCuttingCorners()
    {
        var map = TestData.Grid(
            ".....",
            ".###.",
            ".#...",
            ".#.#.",
            ".....");
        // From (2,1) to (2,3): row y=3 is ".###." so go round.
        var path = PathSearchPort.Search(map, 2, 1, 0, 4)!;
        var (x, y) = (2, 1);
        foreach (var d in path)
        {
            var nx = x + PathSearchPort.DirX[(int)d];
            var ny = y + PathSearchPort.DirY[(int)d];
            Assert.True(map.Walkable(nx, ny));
            if (PathSearchPort.IsDiagonal(d))
                Assert.True(map.Walkable(nx, y) && map.Walkable(x, ny), $"cut a corner at {x},{y} -> {nx},{ny}");
            (x, y) = (nx, ny);
        }
        Assert.Equal((0, 4), (x, y));
    }

    [Fact]
    public void BlockedTargetOrNoRouteFails()
    {
        var map = TestData.Grid(
            "..#..",
            "..#..",
            "..#..");
        Assert.Null(PathSearchPort.Search(map, 0, 0, 2, 1));
        Assert.Null(PathSearchPort.Search(map, 0, 0, 4, 0));
    }

    [Fact]
    public void RealMapPathMatchesWhatTheClientWalked()
    {
        // ro_client on ro_server, 2026-12-11: (156,191) -> (165,185) visited
        // 157,190 158,189 159,188 160,187 161,186 162,185 163,185 164,185 (build/ro_server/live/walk.tsv).
        var map = TestData.Maps["prontera"];
        var path = PathSearchPort.Search(map, 156, 191, 165, 185)!;
        var cells = new List<(int, int)>();
        var (x, y) = (156, 191);
        foreach (var d in path)
        {
            x += PathSearchPort.DirX[(int)d];
            y += PathSearchPort.DirY[(int)d];
            cells.Add((x, y));
        }
        Assert.Equal([(157, 190), (158, 189), (159, 188), (160, 187), (161, 186), (162, 185), (163, 185), (164, 185), (165, 185)], cells);
    }

    [Fact]
    public void EasyPathStopsAtObstacles()
    {
        var map = TestData.Grid(
            ".....",
            ".#...",
            ".....");
        // Diagonal first: (1,1) is the wall, so the straight-line search gives up.
        Assert.Null(PathSearchPort.Search(map, 0, 0, 4, 2, easy: true));
        Assert.NotNull(PathSearchPort.Search(map, 0, 0, 4, 0, easy: true));
    }
}
