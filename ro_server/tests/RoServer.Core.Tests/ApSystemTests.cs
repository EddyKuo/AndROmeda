using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// The AP system (Status/ApPort.cs) and the Windhawk AP effects. Expected values follow rathena (commit 1c33058):
/// status.cpp status_calc_maxap_pc 3611-3643, pc.cpp calc_baseap 13792-13808 and db/re/job_basepoints.yml BaseAp,
/// skill.cpp 9258-9261 / 9823-9828 / 3543 / 5019-5054 / 5309-5323, galestorm.cpp splashSearch, skill.cpp:3271-3272.
/// </summary>
public sealed class ApSystemTests
{
    private const short JobWindhawk = 4257;

    private static Player Windhawk(SkillEnv env, int x, int y, out FakeClient client, int ap = 0)
    {
        var p = env.AddPlayer(x, y, out client, job: JobWindhawk, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['A', 'C', '_', ..] or ['H', 'T', '_', ..] or ['S', 'N', '_', ..]
                     or ['R', 'A', '_', ..] or ['W', 'H', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        p.Character.Option |= UnitOption.OptionFalcon;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        p.Character.Ap = ap;
        return p;
    }

    [Fact]
    public void BaseApComesFromTheTableAndCalcBaseAp()
    {
        var env = new SkillEnv();
        var wh = env.Data.Jobs.Get(JobWindhawk)!;
        Assert.Equal(200, wh.BaseAp[199]); // job_basepoints.yml BaseAp Level 200: 200
        Assert.Equal(0, wh.BaseAp[150]); // no row, ApFactor / ApIncrease 0: calc_baseap = 0 below level 200
        var ranger = env.Data.Jobs.Get(env.Data.Jobs.JobIds["JOB_RANGER"])!;
        Assert.Equal(200, JobDb.CalcBaseAp(200, ranger)); // level >= 200 starts at 200
        Assert.Equal(0, JobDb.CalcBaseAp(99, ranger));
    }

    [Fact]
    public void MaxApIsCalculatedClampedAndSent()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client);
        Assert.Equal(200, p.Status.MaxAp);
        Assert.Equal(200, p.Character.MaxAp);
        // a level below 200 has no base AP: SP_MAXAP goes out when it changes
        p.Character.BaseLevel = 199;
        client.Clear();
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Contains(client.Of<ZcParChange>(), c => c.VarId == ApPort.SpMaxAp && c.Count == 0);
        p.Character.BaseLevel = 200;
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        // AP above the max is cut on the next calculation (status.cpp:6503-6505)
        p.Character.Ap = 500;
        client.Clear();
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(200, p.Character.Ap);
        Assert.Contains(client.Of<ZcParChange>(), c => c.VarId == ApPort.SpAp && c.Count == 200);
        // status_heal: capped at the max, ZC_PAR_CHANGE SP_AP; zap: capped at what is left
        p.Character.Ap = 190;
        client.Clear();
        Assert.Equal(10, env.Run(() => ApPort.Heal(p, 50)));
        Assert.Equal(200, p.Character.Ap);
        Assert.Contains(client.Of<ZcParChange>(), c => c.VarId == ApPort.SpAp && c.Count == 200);
        Assert.Equal(200, env.Run(() => ApPort.Zap(p, 999)));
        Assert.Equal(0, p.Character.Ap);
    }

    [Fact]
    public void ApCostBlocksTheCastAndIsConsumed()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out var client, ap: 100);
        var s = env.Data.Skills.Get(WindhawkSkills.WH_CALAMITYGALE)!;
        Assert.Equal(120, ApPort.Requirement(p, s, 1)); // ApCost 120
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, s, 1)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == WindhawkSkills.WH_CALAMITYGALE && a.Cause == (byte)SkillFail.ApInsufficient);
        p.Character.Ap = 150;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, WindhawkSkills.WH_CALAMITYGALE, 1, p.Id)));
        env.Advance(4000); // 2000 ms variable + 1000 ms fixed cast
        Assert.True(p.Sc.Has(WindhawkSc.CalamityGale));
        Assert.Equal(30, p.Character.Ap);
    }

    [Fact]
    public void GiveApWithTheTrapAndCresciveBoltBonuses()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var trap = env.Data.Skills.Get(WindhawkSkills.WH_FLAMETRAP)!;
        Assert.Equal(3, trap.GiveAp[4]);
        env.Run(() => ApPort.GiveApPos(p, trap, 5));
        Assert.Equal(4, p.Character.Ap); // 3 + 1 with WH_ADVANCED_TRAP >= 3
        p.Skills[WindhawkSkills.WH_ADVANCED_TRAP] = 2;
        env.Run(() => ApPort.GiveApPos(p, trap, 1));
        Assert.Equal(5, p.Character.Ap); // level 1 gives 1, no bonus
        var bolt = env.Data.Skills.Get(WindhawkSkills.WH_CRESCIVE_BOLT)!;
        env.Run(() => ApPort.GiveApId(p, bolt, 10));
        Assert.Equal(7, p.Character.Ap); // GiveAp 2
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WindhawkSc.CresciveBolt, 100, 3, 10000));
        env.Run(() => ApPort.GiveApId(p, bolt, 10));
        Assert.Equal(11, p.Character.Ap); // 2 + 2 at three stacks
    }

    [Fact]
    public void GaleStormGivesTenApForThreeTargets()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var a = env.AddMob("ORK_WARRIOR", 15, 10);
        env.Run(() => SkillImpls.Get(WindhawkSkills.WH_GALESTORM)!.CastEndDamageId(env.Map, p, a, 10, env.Clock.NowMs, 0));
        Assert.Equal(0, p.Character.Ap); // one target
        var b = env.AddMob("ORK_WARRIOR", 16, 10);
        var c = env.AddMob("ORK_WARRIOR", 15, 11);
        var target = a.IsDead ? env.AddMob("ORK_WARRIOR", 15, 10) : a;
        env.Run(() => SkillImpls.Get(WindhawkSkills.WH_GALESTORM)!.CastEndDamageId(env.Map, p, target, 10, env.Clock.NowMs, 0));
        Assert.Equal(10, p.Character.Ap);
        _ = (b, c);
    }

    [Fact]
    public void WindSignGivesApOnRangedHitsOnly()
    {
        var env = new SkillEnv(seed: 3);
        var p = Windhawk(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, WindhawkSc.WindSign, 100, 5, 60000));
        Assert.Equal(40, mob.Sc.Get(WindhawkSc.WindSign)!.Val2); // 8 + 30 + 2 on level 5
        for (var i = 0; i < 100; i++) env.Run(() => WindhawkSkills.WindSignAp(env.Map, p, mob, 0x10)); // BF_SHORT
        Assert.Equal(0, p.Character.Ap);
        for (var i = 0; i < 200; i++) env.Run(() => WindhawkSkills.WindSignAp(env.Map, p, mob, 0x40)); // BF_LONG
        Assert.InRange(p.Character.Ap, 50, 110); // about 40% of 200
    }

    [Fact]
    public void FalconBlocksTheWargWithoutHawkMastery()
    {
        var env = new SkillEnv();
        var p = Windhawk(env, 10, 10, out _);
        var mastery = env.Data.Skills.Get(RangerSkills.RA_WUGMASTERY)!;
        Assert.True(env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGMASTERY)!.CheckCastBegin(env.Map, p, 1))); // WH_HAWK_M learned
        p.Skills.Remove(WindhawkSkills.WH_HAWK_M);
        Assert.False(env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGMASTERY)!.CheckCastBegin(env.Map, p, 1)));
        Assert.False(env.Run(() => SkillImpls.Get(RangerSkills.RA_WUGRIDER)!.CheckCastBegin(env.Map, p, 1)));
        _ = mastery;
    }

    [Fact]
    public void BlitzBeatTriggersOnNormalBowAttacksAtLevelFiveForAWindhawk()
    {
        var env = new SkillEnv(seed: 5);
        var p = Windhawk(env, 10, 10, out var client);
        p.Skills.Remove(WindhawkSkills.WH_HAWKRUSH);
        p.Status.Luk = 300; // rate 1001: every roll passes
        p.Status.Weapon = 11;
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        env.Run(() => WindhawkSkills.NormalAttackTriggers(env.Map, p, mob, env.Clock.NowMs));
        // (class_ & MAPID_THIRDMASK) == MAPID_RANGER for a Windhawk: level min(HT_BLITZBEAT 5, 5), shown with SD_LEVEL (-1)
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.HT_BLITZBEAT);
    }
}
