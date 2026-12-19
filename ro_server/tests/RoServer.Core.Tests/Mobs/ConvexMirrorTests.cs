// The Convex Mirror (SC_BOSSMAPINFO, ZC_BOSS_INFO 0x0293) as rathena: status.cpp:11234-11250 (start), 13263-13286 (the
// first message), 14384-14406 (the 1 s update), clif.cpp:17653-17698 (clif_bossmapinfo), map.cpp:2470-2494 (map_getmob_boss,
// map_id2boss: only boss_monster spawns). It works the same with ro_server's map-wide boss marks on or off.
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Mobs;

public sealed class ConvexMirrorTests
{
    private const int Baphomet = 1039;
    private const long TenMinutes = 600_000; // Convex_Mirror: sc_start SC_BOSSMAPINFO,600000,0

    private static (MobEnv Env, Mob Boss) WithBoss(bool marks, int delay1 = 7_200_000)
    {
        var env = new MobEnv([MobEnv.Line(Baphomet, 50, 50, 1, 1, 1, delay1: delay1, boss: true)], startAi: false, statuses: true);
        env.Data.MinimapBossMarks = marks;
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        return (env, env.Run(() => env.Map.Units.OfType<Mob>().Single()));
    }

    private static bool Mirror(MobEnv env, Player p) =>
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.BossMapInfo, 100, 0, TenMinutes));

    private static string Name(ZcBossInfo b) => Encoding.Latin1.GetString(b.Name).TrimEnd('\0');

    // map_getmob_boss walks bossid_db (map.cpp:2470-2488), an int DB: bucket = id % HASH_SIZE (283), buckets in order, each
    // bucket's tree in key order (db.cpp:112, 997-1000, 1272-1330). Live batch 50 cm on gl_cas01_ (two boss_monster lines):
    // rathena and ro_server named different bosses; ro_server took the first one in its unit list.
    [Theory]
    [InlineData(282, 1)] // ids in buckets 282 and 0: the second one
    [InlineData(0, 0)] // buckets 0 and 1: the first one
    public void WithTwoBossesTheOneFirstInBossidDbHashOrderIsNamed(int bucket, int winner)
    {
        var env = new MobEnv([MobEnv.Line(Baphomet, 50, 50, 1, 1, 1, delay1: 7_200_000, boss: true),
            MobEnv.Line(Baphomet, 40, 40, 1, 1, 1, delay1: 7_200_000, boss: true)], startAi: false, statuses: true);
        var next = 283 * 400_000 + bucket;
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, () => next++));
        var mobs = env.Run(() => env.Map.Units.OfType<Mob>().OrderBy(m => m.Id).ToList());
        Assert.Equal(2, mobs.Count);
        Assert.Equal(bucket, mobs[0].Id % 283);
        var second = mobs[winner];
        var p = env.AddPlayer(5, 5, out var c);
        c.Clear();
        Assert.True(Mirror(env, p));
        var first = Assert.Single(c.Of<ZcBossInfo>());
        Assert.Equal(((uint)second.X, (uint)second.Y), (first.X, first.Y));
        Assert.Equal(second.Data.JapaneseName, Name(first));
    }

    [Fact]
    public void NoBossMonsterOnTheMapSendsTypeZeroAndTheStatusFails()
    {
        var env = new MobEnv(startAi: false, statuses: true);
        env.AddMob("BAPHOMET", 50, 50); // a one-time monster (@monster) is not a boss_monster spawn
        var p = env.AddPlayer(5, 5, out var c);
        c.Clear();
        Assert.False(Mirror(env, p));
        var info = Assert.Single(c.Of<ZcBossInfo>());
        Assert.Equal(0, info.Type); // BOSS_INFO_NOT
        Assert.Equal("", Name(info));
        Assert.False(p.Sc.Has(Sc.BossMapInfo));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAliveBossIsAnnouncedThenFollowedEverySecond(bool marks)
    {
        var (env, boss) = WithBoss(marks);
        var p = env.AddPlayer(5, 5, out var c);
        c.Clear();
        Assert.True(Mirror(env, p));
        Assert.True(p.Sc.Has(Sc.BossMapInfo));
        var first = Assert.Single(c.Of<ZcBossInfo>());
        Assert.Equal((2, 50u, 50u), ((int)first.Type, first.X, first.Y)); // BOSS_INFO_ALIVE_WITHMSG
        Assert.Equal(boss.Data.JapaneseName, Name(first)); // md->db->jname

        c.Clear();
        env.Run(() => env.Map.Relocate(boss, 30, 32));
        env.Advance(1000);
        var update = Assert.Single(c.Of<ZcBossInfo>());
        Assert.Equal((1, 30u, 32u), ((int)update.Type, update.X, update.Y)); // BOSS_INFO_ALIVE, every interval
        c.Clear();
        env.Advance(1000);
        Assert.Single(c.Of<ZcBossInfo>()); // sent even when it did not move
    }

    [Fact]
    public void ADeadBossIsReportedOnceWithTheRespawnTimeThenFollowedAgain()
    {
        var (env, boss) = WithBoss(marks: false, delay1: 7_200_000);
        var p = env.AddPlayer(5, 5, out var c);
        Assert.True(Mirror(env, p));
        c.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, p, boss, 100_000_000, 0));
        Assert.True(boss.IsDead);
        env.Advance(1000);
        var dead = Assert.Single(c.Of<ZcBossInfo>());
        // BOSS_INFO_DEAD: (respawn tick - now) / 1000 + 60 seconds -> 2 h 0 min (clif.cpp:17681-17690)
        Assert.Equal((3, 2, 0), ((int)dead.Type, (int)dead.MinHours, (int)dead.MinMinutes));
        Assert.Equal(boss.Data.JapaneseName, Name(dead));
        c.Clear();
        env.Advance(3000);
        Assert.Empty(c.Of<ZcBossInfo>()); // val2 = 1: once
        Assert.True(p.Sc.Has(Sc.BossMapInfo)); // still waiting for it
    }

    [Fact]
    public void StartingWhileTheBossIsDeadSendsTheRespawnTime()
    {
        var (env, boss) = WithBoss(marks: true, delay1: 3_000_000);
        var p = env.AddPlayer(5, 5, out var c);
        env.Run(() => Combat.StatusDamage(env.Map, p, boss, 100_000_000, 0));
        c.Clear();
        Assert.True(Mirror(env, p));
        var dead = Assert.Single(c.Of<ZcBossInfo>());
        Assert.Equal((3, 0, 51), ((int)dead.Type, (int)dead.MinHours, (int)dead.MinMinutes)); // 3000 + 60 s
    }

    [Fact]
    public void TheStatusRunsOutAfterItsDuration()
    {
        var (env, _) = WithBoss(marks: false);
        var p = env.AddPlayer(5, 5, out var c);
        Assert.True(Mirror(env, p));
        env.Advance(TenMinutes - 2000);
        Assert.True(p.Sc.Has(Sc.BossMapInfo));
        env.Advance(3000);
        Assert.False(p.Sc.Has(Sc.BossMapInfo));
        var count = c.Of<ZcBossInfo>().Count();
        env.Advance(3000);
        Assert.Equal(count, c.Of<ZcBossInfo>().Count());
    }
}
