// GameWorld.Map creates one MapInstance per map even when many threads ask for it at once (perf3, 2026-12-18:
// ConcurrentDictionary.GetOrAdd ran its factory twice and the unused copy's actor kept running).
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class MapCreateOnceTests
{
    [Fact]
    public void ManyThreadsAskingForANewMapGetOneInstance()
    {
        for (var round = 0; round < 20; round++)
        {
            var data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid("....", "....", "....") });
            var world = new GameWorld(data, new ManualClock(0)) { RunActors = false, SpawnMobs = false };
            using var start = new Barrier(16);
            var got = new MapInstance?[16];
            Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
            {
                start.SignalAndWait();
                got[i] = world.Map("test");
            });
            var first = Assert.Single(world.LoadedMaps);
            Assert.All(got, m => Assert.Same(first, m));
            Assert.Same(first, world.LoadedMap("test"));
        }
    }
}
