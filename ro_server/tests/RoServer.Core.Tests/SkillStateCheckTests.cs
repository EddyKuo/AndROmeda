using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// skill_check_condition_castbegin's state switch (rathena src/map/skill.cpp:9036-9150, commit 1c33058) in
/// UnitSkill.StateFail, with the per-skill warg checks of skill.cpp:8778-8800. The State of each skill comes from
/// db/re/skill_db.yml.
/// </summary>
public sealed class SkillStateCheckTests
{
    private const short JobWindhawk = 4257, JobRanger = 4012;

    private static Player Setup(SkillEnv env, out FakeClient client, short job)
    {
        var p = env.AddPlayer(10, 10, out client, job: job, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['H', 'T', '_', ..] or ['S', 'N', '_', ..] or ['R', 'A', '_', ..]
                     or ['W', 'H', '_', ..] or ['A', 'C', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    [Theory]
    [InlineData(SkillIds.HT_BLITZBEAT)]
    [InlineData(SkillIds.HT_DETECTING)]
    [InlineData(WindhawkSkills.WH_HAWKRUSH)]
    [InlineData(WindhawkSkills.WH_HAWKBOOMERANG)]
    [InlineData(WindhawkSkills.WH_WILD_WALK)]
    public void FalconStateNeedsTheFalcon(int skillId)
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobWindhawk);
        var s = env.Data.Skills.Get(skillId)!;
        Assert.Equal(3, s.Require.State); // ST_FALCON in skill_db.yml
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State)));
        p.Character.Option |= UnitOption.OptionFalcon;
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State)));
    }

    [Fact]
    public void FalconAssaultFailsWithoutTheFalconThroughCastBegin()
    {
        var env = new SkillEnv();
        var p = Setup(env, out var client, JobWindhawk);
        var s = env.Data.Skills.Get(SkillIds.HT_DETECTING)!;
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, s, 4)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == SkillIds.HT_DETECTING && a.Cause == (byte)SkillFail.Level);
        p.Character.Option |= UnitOption.OptionFalcon;
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, s, 4)));
    }

    [Theory]
    [InlineData(RangerSkills.RA_WUGBITE)]
    [InlineData(RangerSkills.RA_SENSITIVEKEEN)]
    public void WugStateNeedsTheWargAtSide(int skillId)
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        var s = env.Data.Skills.Get(skillId)!;
        Assert.Equal(10, s.Require.State); // ST_WUG
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State)));
        p.Character.Option |= UnitOption.OptionWugRider; // riding is not pc_iswug
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State)));
        p.Character.Option = UnitOption.OptionWug;
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State)));
    }

    [Fact]
    public void WargStrikeNeedsTheWargAtSideOrRidden()
    {
        var env = new SkillEnv();
        var p = Setup(env, out var client, JobRanger);
        var impl = SkillImpls.Get(RangerSkills.RA_WUGSTRIKE)!;
        Assert.False(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == RangerSkills.RA_WUGSTRIKE);
        p.Character.Option = UnitOption.OptionWug;
        Assert.True(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        p.Character.Option = UnitOption.OptionWugRider;
        Assert.True(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
    }

    [Fact]
    public void CartStateSendsTheCartFailCause()
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        // ST_CART fails with USESKILL_FAIL_CART (clif.hpp:464)
        Assert.Equal((SkillFail)57, env.Run(() => UnitSkill.StateFail(env.Map, p, 4)));
    }

    [Fact]
    public void RidingAndPecoStates()
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, 2))); // ST_RIDING
        p.Character.Option = UnitOption.OptionDragon1; // a dragon counts for ST_RIDING (skill.cpp:9045)
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, 2)));
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, 15))); // but not for ST_PECO
        p.Character.Option = UnitOption.OptionRiding;
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, 15)));
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, 11))); // ST_RIDINGWUG
    }

    [Fact]
    public void ElementalSpiritStateSendsElSummon()
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        var s = env.Data.Skills.Get(ElementalSkills.SO_EL_CONTROL)!;
        Assert.Equal(13, s.Require.State);
        Assert.Equal((SkillFail)79, env.Run(() => UnitSkill.StateFail(env.Map, p, s.Require.State))); // USESKILL_FAIL_EL_SUMMON
    }

    [Fact]
    public void RecoverWeightRateFailsWhenOverweight()
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, 6)));
        p.Status.Weight = p.Status.MaxWeight * 70 / 100; // natural_heal_weight_rate 70 (battle conf default)
        Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, 6))); // regen.state.overweight changes only in pc_updateweightstatus
        env.Run(() => Status.WeightStatus.Update(p, env.Data));
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, 6)));
    }

    [Fact]
    public void StanceStatesAcceptUniverseStance()
    {
        var env = new SkillEnv();
        var p = Setup(env, out _, JobRanger);
        for (var st = 16; st <= 19; st++) Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, st)));
        env.Run(() => Status.StatusChange.Start(env.Map, p, p, 710, 10000, 1, 10000)); // SC_UNIVERSESTANCE
        for (var st = 16; st <= 19; st++) Assert.Null(env.Run(() => UnitSkill.StateFail(env.Map, p, st)));
    }
}
