using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.GameApi.Tests;

/// <summary>mob_once_spawn with a negative class (mob.cpp:691, 720-723): the Dead Branch and the other branches and boxes.</summary>
public sealed class RandomMonsterSpawnTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Theory]
    [InlineData(MobSummonDb.BranchOfDeadTree)]
    [InlineData(MobSummonDb.PoringBox)]
    [InlineData(MobSummonDb.BloodyDeadBranch)]
    [InlineData(MobSummonDb.RedPouchOfSurprise)]
    public void ABranchCallsAMonsterThatAttacks(int group)
    {
        var p = _w.AddPlayer("Branch" + group);
        var ids = _w.Api.Monster.Spawn(TestWorld.Npc(p), new MonsterSpawn(p.Map!.Name, -1, -1, (-1 - group).ToString(), 3));
        Assert.Equal(3, ids.Value!.Count);
        var mobs = OnMap.Run(p.Map!, () => p.Map!.Units.OfType<Mob>().Where(m => ids.Value.Contains(m.Id)).ToList());
        Assert.Equal(3, mobs.Count);
        Assert.All(mobs, m => Assert.True(m.Mode.HasFlag(MobMode.Aggressive | MobMode.CanAttack | MobMode.CanMove)));
        Assert.All(mobs, m => Assert.InRange(Math.Max(Math.Abs(m.X - p.X), Math.Abs(m.Y - p.Y)), 0, 3)); // beside the one who used it
    }

    [Fact]
    public void AnUnknownGroupCallsNothing()
    {
        var p = _w.AddPlayer("Branch9");
        Assert.Empty(_w.Api.Monster.Spawn(TestWorld.Npc(p), new MonsterSpawn(p.Map!.Name, -1, -1, "-100")).Value!);
    }
}
