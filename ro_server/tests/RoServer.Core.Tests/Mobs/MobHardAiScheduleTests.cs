// Which monsters think on which tick when the map's hard AI timer stops on an empty map (Units/MobAi.cs MobHardAiTimer).
// rathena 1c33058: mob_ai_hard walks the players (map_foreachpc, mob.cpp:2468-2477), mob_ai_sub_foreachclient wakes the
// monsters within AREA_SIZE + ACTIVE_AI_RANGE of each (mob.cpp:2349-2353), mob_ai_lazy runs every monster every second
// with mob_active_time / boss_active_time (mob.cpp:2359-2466), do_init_mob starts both (mob.cpp:7363-7364).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Mobs;

public sealed class MobHardAiScheduleTests
{
    [Fact]
    public void AnEmptyMapStopsTheHardAiButItsMonstersStillRespawn()
    {
        var env = new MobEnv([MobEnv.Line(1002, 22, 20, 1, 1, 1, delay1: 2000)]);
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var mob = env.Run(() => env.Map.Units.OfType<Mob>().Single());
        env.Advance(150); // the 10_100 tick finds nobody
        Assert.True(MobAi.HardAiSuspended(env.Map));
        var thought = mob.NextThinkTime;
        env.Advance(3000);
        Assert.Equal(thought, mob.NextThinkTime); // no hard think without a player

        var p = env.AddPlayer(20, 20, out _);
        Assert.False(MobAi.HardAiSuspended(env.Map));
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 100_000, 0));
        Assert.True(mob.IsDead);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(200);
        Assert.True(MobAi.HardAiSuspended(env.Map)); // nobody again
        env.Advance(3000); // spawn timers are not the AI timer: the monster comes back on the empty map
        Assert.Same(env.Map, mob.Map);
        Assert.False(mob.IsDead);
        Assert.True(MobAi.HardAiSuspended(env.Map));
    }

    [Fact]
    public void APlayerArrivingWakesTheMonstersOnTheOldHundredMillisecondGrid()
    {
        var env = new MobEnv(); // clock 10_000: the hard ticks are 10_100, 10_200, ...
        var zombie = env.AddMob("ZOMBIE", 26, 20);
        env.Advance(1234);
        Assert.True(MobAi.HardAiSuspended(env.Map));
        var p = env.AddPlayer(20, 20, out _); // 11_234
        Assert.False(MobAi.HardAiSuspended(env.Map));
        env.Advance(65); // 11_299: the next tick is 11_300, not 11_334
        Assert.Equal(0, zombie.TargetId);
        env.Advance(1);
        Assert.Equal(11_300, zombie.NextThinkTime);
        Assert.Equal(p.Id, zombie.TargetId);
    }

    [Fact]
    public async Task APlayerStillLoadingTheMapWakesItsMonsters()
    {
        // map_foreachpc sees a player whose client is still loading: pc_setpos has set sd->m, x and y (pc.cpp:7121-7124)
        var env = new MobWarpTests.Env(mobWarp: 0);
        env.Run(env.Dst, () => MobAi.Start(env.Dst)); // SpawnMobs is off in this env
        var zombie = env.AddMob(env.Dst, "ZOMBIE", 26, 20);
        env.Advance(300);
        Assert.True(MobAi.HardAiSuspended(env.Dst));
        var p = MobWarpTests.AddPlayer(env, env.Src, 10, 10);
        Assert.True(env.World.TryAddOnline(p));
        var warp = env.World.WarpAsync(p, "dst", 20, 20);
        env.Pump();
        Assert.True(await warp);
        Assert.Null(p.Map);
        Assert.Same(env.Dst, p.PendingMap);
        Assert.False(MobAi.HardAiSuspended(env.Dst));
        env.Advance(200);
        Assert.False(MobAi.HardAiSuspended(env.Dst)); // the loading player keeps it running
        Assert.Contains(p.CharId, zombie.Spotted); // mob_ai_sub_hard_timer: mob_add_spotted, then mob_ai_sub_hard
        Assert.True(zombie.NextThinkTime > 10_300, $"last think {zombie.NextThinkTime}");
    }

    [Fact]
    public void WithMonsterAi0x20TheHardTimerRunsTheLazyAiOnAnEmptyMap()
    {
        // mob_ai_hard: battle_config.mob_ai&0x20 runs map_foreachmob(mob_ai_sub_lazy) every 100 ms, players or not (mob.cpp:2470-2471)
        var env = new MobEnv(battle: new Dictionary<string, string> { ["monster_ai"] = "32" });
        env.AddMob("PORING", 30, 30);
        env.Advance(1000);
        Assert.False(MobAi.HardAiSuspended(env.Map));
    }

    [Fact]
    public void BossActiveTimeKeepsABossThinkingAfterThePlayersLeft()
    {
        var env = new MobEnv(battle: new Dictionary<string, string> { ["boss_active_time"] = "3000", ["mob_active_time"] = "0" });
        var boss = env.AddMob("BAPHOMET", 30, 30);
        var poring = env.AddMob("PORING", 32, 30);
        Assert.True((boss.Mode & MobMode.StatusImmune) != 0);
        Assert.True((poring.Mode & MobMode.StatusImmune) == 0);
        var p = env.AddPlayer(30, 45, out _); // 15 cells away: within AREA_SIZE + ACTIVE_AI_RANGE (18), outside their view
        env.Advance(450);
        Assert.Equal(10_400, boss.LastPcNearTime);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        var poringThought = poring.NextThinkTime;
        env.Advance(5000);
        Assert.True(MobAi.HardAiSuspended(env.Map));
        // mob_ai_sub_lazy (mob.cpp:2388-2397): the boss runs mob_ai_sub_hard on the lazy ticks 11_000, 12_000, 13_000 while
        // tick - last_pcneartime < boss_active_time, then last_pcneartime is cleared on 14_000
        Assert.Equal(13_000, boss.NextThinkTime);
        Assert.Equal(0, boss.LastPcNearTime);
        Assert.Equal(poringThought, poring.NextThinkTime); // mob_active_time 0: nothing for the others
    }

    [Fact]
    public void MonsterAiIsTheSameAsWithATimerThatNeverStops()
    {
        foreach (var seed in new[] { 1, 7, 42 })
        {
            var stops = Scenario(seed, stopping: true);
            var keeps = Scenario(seed, stopping: false);
            Assert.Equal(keeps.Count, stops.Count);
            for (var i = 0; i < keeps.Count; i++) Assert.True(keeps[i] == stops[i], $"seed {seed} step {i}:\n{keeps[i]}\n{stops[i]}");
        }
    }

    /// <summary>
    /// Monsters on spawn lines, a player who arrives at an odd millisecond, stands among them, leaves and comes back.
    /// stopping: false runs the hard and lazy AI from plain interval timers that never stop (the old scheduling).
    /// </summary>
    private static List<string> Scenario(int seed, bool stopping)
    {
        var env = new MobEnv(
            [MobEnv.Line(1015, 30, 30, 8, 8, 6, delay1: 1500), MobEnv.Line(1002, 30, 30, 10, 10, 6, delay1: 1200)],
            seed: seed, battle: new Dictionary<string, string> { ["mob_active_time"] = "2500", ["boss_active_time"] = "0" },
            startAi: stopping);
        if (!stopping)
            env.Run(() =>
            {
                var now = env.Map.Now;
                env.Map.Actor.AddTimer(now + MobAi.MinMobThinkTime, tick => MobAi.HardTimer(env.Map, tick), MobAi.MinMobThinkTime);
                env.Map.Actor.AddTimer(now + MobAi.MinMobThinkTime * 10, tick => MobAi.LazyTimer(env.Map, tick), MobAi.MinMobThinkTime * 10);
            });
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var log = new List<string>();
        var players = new List<Player>();
        var clients = new List<FakeClient>();
        string Who(int id) => players.FindIndex(x => x.Id == id) is var i and >= 0 ? $"P{i}" : id.ToString();
        void Snap()
        {
            var mobs = env.Run(() => env.Map.Units.OfType<Mob>().OrderBy(m => m.Id)
                .Select(m => $"{m.Id}:{m.X},{m.Y} hp{m.Hp} t{Who(m.TargetId)} n{m.NextThinkTime} l{m.LastPcNearTime} s{m.Spotted.Count} {m.SkillState}").ToList());
            var packets = string.Join(";", clients.Select(c => string.Join(",", c.Sent.Select(x => x.GetType().Name))));
            var pcs = string.Join(";", players.Select(x => $"{x.X},{x.Y} {x.Character.Hp}"));
            log.Add($"{env.Clock.NowMs} {string.Join(" | ", mobs)} [{packets}] {pcs}");
        }
        void Steps(int count, int ms)
        {
            for (var i = 0; i < count; i++)
            {
                env.Advance(ms);
                Snap();
            }
        }
        Steps(30, 97); // nobody there
        players.Add(env.AddPlayer(30, 30, out var c0));
        clients.Add(c0);
        Steps(60, 53); // among them
        env.Run(() => env.Map.Remove(players[0], VanishType.Teleport));
        Steps(60, 71); // gone: mob_active_time keeps the ones it met thinking for a while
        players.Add(env.AddPlayer(45, 44, out var c1));
        clients.Add(c1);
        Steps(40, 61); // another one at the edge of their range
        return log;
    }
}
