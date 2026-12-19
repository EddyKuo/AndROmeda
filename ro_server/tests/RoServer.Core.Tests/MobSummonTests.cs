using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>AM_CANNIBALIZE / AM_SPHEREMINE and the summon rules of Units/MobSummons.cs.</summary>
public sealed class MobSummonTests
{
    private static Player Alchemist(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: 18 /* JOB_ALCHEMIST */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("AM_", StringComparison.Ordinal) || s.Name.StartsWith("MC_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static Mob[] Summons(SkillEnv env, Player p) =>
        env.Run(() => env.Map.Units.OfType<Mob>().Where(m => m.MasterId == p.Id).ToArray());

    [Fact]
    public void CannibalizeSummonsAPlantForItsMasterUntilTheTimeRunsOut()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        env.Run(() => SkillImpls.Get(SkillIds.AM_CANNIBALIZE)!.CastEndPos2(env.Map, p, 12, 10, 1, env.Clock.NowMs, 0));
        var plant = Assert.Single(Summons(env, p));
        Assert.Equal(MobSummons.MobIdGMandragora, plant.Data.Id);
        Assert.Equal(MobAiType.Flora, plant.SpecialAi);
        Assert.Equal(p.DisplayName, plant.Name); // mob_once_spawn_sub with status_get_name(src)
        Assert.Equal(1500 + 200 * 1 + 10 * 99, plant.MaxHp);
        Assert.Equal(plant.MaxHp, plant.Hp);
        // status.cpp:2937-2939 adds MD_CANATTACK|MD_AGGRESSIVE; slaves_inherit_mode's SC_MODECHANGE is refused on the
        // fresh spawn (status.cpp:2840-2841, 10173), so the plant keeps that mode
        Assert.True((plant.Mode & (MobMode.Aggressive | MobMode.CanAttack)) == (MobMode.Aggressive | MobMode.CanAttack));
        Assert.True((plant.Mode & MobMode.CanMove) == (plant.Data.Mode & MobMode.CanMove));
        Assert.Equal(p.Status.Speed, plant.Speed); // slaves_inherit_speed 3
        env.Advance(300_000 + 200);
        Assert.Empty(Summons(env, p));
    }

    [Fact]
    public void MarineSphereKeepsItsSpeedAndGetsTheSkillHp()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        env.Run(() => SkillImpls.Get(SkillIds.AM_SPHEREMINE)!.CastEndPos2(env.Map, p, 12, 10, 5, env.Clock.NowMs, 0));
        var sphere = Assert.Single(Summons(env, p));
        Assert.Equal(MobAiType.Sphere, sphere.SpecialAi);
        Assert.Equal(2000 + 400 * 5, sphere.MaxHp);
        Assert.Equal(sphere.Data.Status.Speed, sphere.Speed);
    }

    [Fact]
    public void CannibalizeCountsTheCastersPlants()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        var impl = SkillImpls.Get(SkillIds.AM_CANNIBALIZE)!;
        // level 5: 6 - 5 = 1 plant at a time
        Assert.True(env.Run(() => impl.CheckCastEndPos(env.Map, p, 12, 10, 5)));
        env.Run(() => impl.CastEndPos2(env.Map, p, 12, 10, 5, env.Clock.NowMs, 0));
        Assert.False(env.Run(() => impl.CheckCastEndPos(env.Map, p, 12, 11, 5)));
        // alchemist_summon_setting&4 (renewal default 12): another plant type cannot join
        Assert.False(env.Run(() => impl.CheckCastEndPos(env.Map, p, 12, 11, 4)));
    }

    [Fact]
    public void PlantsFightForTheirMasterAndNormalMonstersLeaveThemAlone()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        var other = env.AddPlayer(20, 20, out _, job: 1, baseLv: 50);
        env.Run(() => SkillImpls.Get(SkillIds.AM_CANNIBALIZE)!.CastEndPos2(env.Map, p, 12, 10, 1, env.Clock.NowMs, 0));
        var plant = Assert.Single(Summons(env, p));
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() =>
        {
            Assert.True(Combat.IsEnemy(plant, mob));
            Assert.False(Combat.IsEnemy(plant, p));
            Assert.False(Combat.IsEnemy(plant, other)); // no PvP: the master's rules
            Assert.False(Combat.IsEnemy(mob, plant)); // BCT_PARTY for normal monsters
            Assert.False(Combat.IsEnemy(p, plant));
            Assert.False(Combat.IsEnemy(other, plant)); // alchemist_summon_setting&1 is off
        });
        // the plant takes the master's target (mob_ai_sub_hard_slavemob)
        env.Run(() => Combat.UnitAttack(env.Map, p, mob.Id, 1));
        env.Run(() => MobSummons.SlaveAi(env.Map, plant, env.Clock.NowMs + 2000));
        Assert.Equal(mob.Id, plant.TargetId);
    }

    [Fact]
    public void ASummonDiesWhenItsMasterIsGone()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        env.Run(() => SkillImpls.Get(SkillIds.AM_CANNIBALIZE)!.CastEndPos2(env.Map, p, 12, 10, 1, env.Clock.NowMs, 0));
        var plant = Assert.Single(Summons(env, p));
        env.Run(() => env.Map.Remove(p, World.VanishType.Teleport));
        env.Run(() => MobSummons.SlaveAi(env.Map, plant, env.Clock.NowMs));
        Assert.True(plant.IsDead);
    }

    [Fact]
    public void PlayerSummonsGiveNoExpAndOnlySpheresDrop()
    {
        var env = new SkillEnv();
        var p = Alchemist(env, 10, 10);
        env.Run(() => SkillImpls.Get(SkillIds.AM_CANNIBALIZE)!.CastEndPos2(env.Map, p, 12, 10, 1, env.Clock.NowMs, 0));
        var plant = Assert.Single(Summons(env, p));
        Assert.Equal((true, false), MobSummons.RewardRule(env.Map, plant));
        env.Run(() => SkillImpls.Get(SkillIds.AM_SPHEREMINE)!.CastEndPos2(env.Map, p, 13, 10, 1, env.Clock.NowMs, 0));
        var sphere = Summons(env, p).Single(m => m.SpecialAi == MobAiType.Sphere);
        Assert.Equal((true, true), MobSummons.RewardRule(env.Map, sphere)); // alchemist_summon_reward 1
    }
}
