// Regression tests for the fd9ec6c review (I12, M3, M8): monsters' delayed damage,
// the lazy AI right after a spawn, and the MVP counting damage taken.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Mobs;

public sealed class ReviewFixMobTests
{
    private sealed class HighRandom : IBattleRandom { public int Next(int n) => n - 1; }

    // I12: battle_delay_damage_sub (battle.cpp:389-395) only needs the attacker to still exist on the target's
    // map. A monster with a spawn line that dies mid-swing stays in id_db, so its hit still lands.
    [Fact]
    public void SpawnedMonsterThatDiesMidSwingStillHits()
    {
        var env = new MobEnv([MobEnv.Line(1002, 22, 20, 1, 1, 1, delay1: 5000, boss: true)]);
        env.Run(() => Spawner.SpawnAll(env.Map, env.Data, env.NewId));
        var mob = env.Run(() => env.Map.Units.OfType<Mob>().Single());
        var p = env.AddPlayer(20, 20, out _);
        var hp = p.Character.Hp;
        env.Run(() => Combat.DelayDamage(env.Map, env.Map.Now, 500, mob, p, 7, DamageLevel.Def, 1, false));
        env.Advance(300);
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 100_000, 0)); // the player kills it first
        Assert.True(mob.IsDead);
        Assert.Equal(hp, p.Character.Hp);
        env.Advance(200);
        Assert.Equal(hp - 7, p.Character.Hp);
    }

    [Fact]
    public void SummonedMonsterThatDiesMidSwingMisses()
    {
        var env = new MobEnv();
        var mob = env.AddMob("PORING", 22, 20); // no spawn line: unit_free on death, map_id2bl finds nothing
        var p = env.AddPlayer(20, 20, out _);
        var hp = p.Character.Hp;
        env.Run(() => Combat.DelayDamage(env.Map, env.Map.Now, 500, mob, p, 7, DamageLevel.Def, 1, false));
        env.Advance(300);
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 100_000, 0));
        env.Advance(200);
        Assert.Equal(hp, p.Character.Hp);
    }

    // M8: a monster's normal attack is logged as tanked damage of the player it hit (status.cpp:1669-1672).
    [Fact]
    public void MonsterNormalAttackIsLoggedAsTankedDamage()
    {
        var env = new MobEnv();
        var mob = env.AddMob("PORING", 22, 20);
        var p = env.AddPlayer(20, 20, out _);
        env.Run(() => Combat.DelayDamage(env.Map, env.Map.Now, 500, mob, p, 7, DamageLevel.Def, 1, false));
        env.Advance(500);
        var e = Assert.Single(mob.DamageLog);
        Assert.Equal((p.CharId, 0L, 7L), (e.CharId, e.Damage, e.DamageTanked));
    }

    // M8: mob_data::get_mvp_player compares dmg + dmg_tanked (mob.cpp:2910-2926).
    [Fact]
    public void TankCanBeTheMvp()
    {
        var env = new RewardEnv(TestData.Battle);
        var dealer = env.AddPlayer(30, 30, out var c1);
        var tank = env.AddPlayer(31, 30, out var c2);
        var mvpMob = TestData.Mobs.Get(1039)!; // Baphomet
        Assert.True(mvpMob.IsMvp);
        var rnd = new HighRandom(); // every roll fails: no drops
        env.Run(() => MobRewards.Distribute(env.Map, mvpMob, mvpMob.Level, 25, 25, [(dealer, 100), (tank, 50)], env.Data, dealer, rnd, [0, 100]));
        Assert.Contains(c1.Of<ZcMvp>(), m => m.Aid == (uint)tank.Id);
    }

    // M3: mob_spawn sets last_skillcheck (mob.cpp:1194); the lazy AI waits MOB_SKILL_INTERVAL after it (mob.cpp:2406-2408).
    [Fact]
    public void SpawnSetsLastSkillCheck()
    {
        var env = new MobEnv();
        var mob = env.AddMob("PORING", 22, 20);
        Assert.Equal(env.Clock.NowMs, mob.LastSkillCheck);
        Assert.Equal(1000, MobAi.MobSkillInterval);
    }
}
