using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Hyper Novice skills (Skills/HyperNoviceSkills.cs). Expected values follow rathena src/map/skills/novice/*.cpp,
/// skill.cpp, status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class HyperNoviceSkillTests
{
    private const short JobHyperNovice = 4307;
    private const int SzMedium = 1, Alt = HyperNoviceSkills.AltDmgFlag;

    private static Player Hyper(SkillEnv env, int x, int y, int study = 10)
    {
        var p = env.AddPlayer(x, y, out _, job: JobHyperNovice, baseLv: 200, intStat: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['H', 'N', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        p.Skills[HyperNoviceSkills.HN_SELFSTUDY_TATICS] = study;
        p.Skills[HyperNoviceSkills.HN_SELFSTUDY_SOCERY] = study;
        env.Run(() => StatusNotify.Recalc(p, env.Data)); // the tree is not built: the test learns the skills directly
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, Player? p = null, int size = SzMedium) =>
        new(u, BlType.Pc, new StatusData(), level, 2, 0, 1, size, 0, p);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv, int mflag = 0)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, mflag);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (HyperNoviceSkills.HN_SELFSTUDY_TATICS, "HN_SELFSTUDY_TATICS"), (HyperNoviceSkills.HN_SELFSTUDY_SOCERY, "HN_SELFSTUDY_SOCERY"),
                     (HyperNoviceSkills.HN_DOUBLEBOWLINGBASH, "HN_DOUBLEBOWLINGBASH"), (HyperNoviceSkills.HN_MEGA_SONIC_BLOW, "HN_MEGA_SONIC_BLOW"),
                     (HyperNoviceSkills.HN_SHIELD_CHAIN_RUSH, "HN_SHIELD_CHAIN_RUSH"), (HyperNoviceSkills.HN_SPIRAL_PIERCE_MAX, "HN_SPIRAL_PIERCE_MAX"),
                     (HyperNoviceSkills.HN_METEOR_STORM_BUSTER, "HN_METEOR_STORM_BUSTER"), (HyperNoviceSkills.HN_JUPITEL_THUNDER_STORM, "HN_JUPITEL_THUNDER_STORM"),
                     (HyperNoviceSkills.HN_JACK_FROST_NOVA, "HN_JACK_FROST_NOVA"), (HyperNoviceSkills.HN_HELLS_DRIVE, "HN_HELLS_DRIVE"),
                     (HyperNoviceSkills.HN_GROUND_GRAVITATION, "HN_GROUND_GRAVITATION"), (HyperNoviceSkills.HN_NAPALM_VULCAN_STRIKE, "HN_NAPALM_VULCAN_STRIKE"),
                     (HyperNoviceSkills.HN_BREAKINGLIMIT, "HN_BREAKINGLIMIT"), (HyperNoviceSkills.HN_RULEBREAK, "HN_RULEBREAK"),
                     (HyperNoviceSkills.HN_OVERCOMING_CRISIS, "HN_OVERCOMING_CRISIS"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(HyperNoviceSc.Groundgravity, sc.IdOf("GROUNDGRAVITY"));
        Assert.Equal(HyperNoviceSc.Shieldchainrush, sc.IdOf("SHIELDCHAINRUSH"));
        Assert.Equal(HyperNoviceSc.Mistyfrost, sc.IdOf("MISTYFROST"));
        Assert.Equal(HyperNoviceSc.Breakinglimit, sc.IdOf("BREAKINGLIMIT"));
        Assert.Equal(HyperNoviceSc.Rulebreak, sc.IdOf("RULEBREAK"));
        Assert.Equal(HyperNoviceSc.OvercomingCrisis, sc.IdOf("OVERCOMING_CRISIS"));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio; HN_SELFSTUDY_* at 10.
    [Theory]
    [InlineData(HyperNoviceSkills.HN_DOUBLEBOWLINGBASH, 10, 0, 9100)] // 250 + 4000 + 300
    [InlineData(HyperNoviceSkills.HN_SHIELD_CHAIN_RUSH, 10, 0, 27800)] // 600 + 13000 + 300
    [InlineData(HyperNoviceSkills.HN_SPIRAL_PIERCE_MAX, 10, 0, 42380)] // (1000 + 15000 + 300) * 130%
    [InlineData(HyperNoviceSkills.HN_JUPITEL_THUNDER_STORM, 10, 0, 40260)] // (18000 + 300) * 2, + 10%
    [InlineData(HyperNoviceSkills.HN_HELLS_DRIVE, 10, 0, 24420)] // (1700 + 9000 + 400) * 2, + 10%
    [InlineData(HyperNoviceSkills.HN_NAPALM_VULCAN_STRIKE, 10, 0, 17400)] // (350 + 6500 + 400) * 2, + 20%
    [InlineData(HyperNoviceSkills.HN_GROUND_GRAVITATION, 10, Alt, 36800)] // first hit: 3000 + 15000 + 400, no amplification
    [InlineData(HyperNoviceSkills.HN_GROUND_GRAVITATION, 10, 0, 17600)] // field: (800 + 7000 + 200) * 2, + 10%
    [InlineData(HyperNoviceSkills.HN_JACK_FROST_NOVA, 10, Alt, 4600)] // first hit: 2000 + 300
    [InlineData(HyperNoviceSkills.HN_JACK_FROST_NOVA, 10, 0, 12540)] // explosion: (400 + 5000 + 300) * 2, + 10%
    [InlineData(HyperNoviceSkills.HN_METEOR_STORM_BUSTER, 10, Alt, 8800)] // fall: (300 + 3200 + 500) * 2, + 10%
    [InlineData(HyperNoviceSkills.HN_METEOR_STORM_BUSTER, 10, 0, 5100)] // explosion: 450 + 1600 + 500
    public void Ratios(int skillId, int lv, int mflag, int expected)
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(expected, Ratio(skillId, Side(p, 200, p), Side(mob, 99), lv, mflag));
    }

    [Fact]
    public void MegaSonicBlowDoublesOnAWoundedTarget()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        Assert.Equal(17800, Ratio(HyperNoviceSkills.HN_MEGA_SONIC_BLOW, Side(p, 200, p), Side(mob, 99), 10)); // 900 + 7500 + 500
        env.Run(() => Combat.StatusDamage(env.Map, null, mob, mob.MaxHp * 3 / 4, 0));
        Assert.True(Combat.Hp(mob) < Combat.MaxHp(mob) / 2, $"{Combat.Hp(mob)} / {Combat.MaxHp(mob)}");
        Assert.Equal(35600, Ratio(HyperNoviceSkills.HN_MEGA_SONIC_BLOW, Side(p, 200, p), Side(mob, 99), 10));
    }

    [Fact]
    public void RuleBreakRaisesTheMagicAfterTheStudy()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HyperNoviceSkills.HN_RULEBREAK, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(HyperNoviceSc.Rulebreak));
        Assert.Equal(40260 + 40260 * 70 / 100, Ratio(HyperNoviceSkills.HN_JUPITEL_THUNDER_STORM, Side(p, 200, p), Side(mob, 99), 10));
        Assert.Equal(17400 + 17400 * 40 / 100, Ratio(HyperNoviceSkills.HN_NAPALM_VULCAN_STRIKE, Side(p, 200, p), Side(mob, 99), 10));
        Assert.Equal(36800 + 36800 * 50 / 100, Ratio(HyperNoviceSkills.HN_GROUND_GRAVITATION, Side(p, 200, p), Side(mob, 99), 10, Alt));
        // weapon skills are not raised
        Assert.Equal(9100, Ratio(HyperNoviceSkills.HN_DOUBLEBOWLINGBASH, Side(p, 200, p), Side(mob, 99), 10));
    }

    [Fact]
    public void BreakingLimitRaisesTheWeaponSkills()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        Assert.Equal(1000, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_MEGA_SONIC_BLOW, 1000));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HyperNoviceSkills.HN_BREAKINGLIMIT, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(HyperNoviceSc.Breakinglimit));
        Assert.Equal(2000, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_MEGA_SONIC_BLOW, 1000));
        Assert.Equal(2200, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_SHIELD_CHAIN_RUSH, 1000));
        Assert.Equal(2200, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_DOUBLEBOWLINGBASH, 1000));
        Assert.Equal(2300, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_SPIRAL_PIERCE_MAX, 1000));
        Assert.Equal(1000, HyperNoviceSkills.SourceDamage(p, HyperNoviceSkills.HN_JUPITEL_THUNDER_STORM, 1000));
        Assert.Equal(2000, ThirdJobHooks2.SourceSkillDamage(p, HyperNoviceSkills.HN_MEGA_SONIC_BLOW, 1000));
    }

    [Fact]
    public void DoubleBowlingBashHitsMoreWithMoreTargets()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        var impl = SkillImpls.Get(HyperNoviceSkills.HN_DOUBLEBOWLINGBASH)!;
        foreach (var (count, div) in new[] { (1, 3), (3, 6), (9, 7) })
        {
            var d = new DamageData { Div = 3, MiscFlag = count };
            impl.ModifyDamageData(d, Side(p, 200, p), Side(mob, 99), 10);
            Assert.Equal(div, d.Div);
        }
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, HyperNoviceSkills.HN_DOUBLEBOWLINGBASH, 10, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(HyperNoviceSc.Hnnoweapon)); // Duration2 1000
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void ShieldChainRushAndGroundGravityStatuses()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, HyperNoviceSc.Shieldchainrush, 100, 0, 5000));
        Assert.Equal(110, HyperNoviceSkills.TargetDamage(mob, 100, 0x04)); // any hit
        Assert.Equal(20, HyperNoviceSkills.Slow(mob.Sc));
        var mob2 = env.AddMob("ORK_WARRIOR", 14, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob2, HyperNoviceSc.Groundgravity, 100, 0, 5000));
        Assert.Equal(110, HyperNoviceSkills.TargetDamage(mob2, 100, 0x02)); // magic
        Assert.Equal(100, HyperNoviceSkills.TargetDamage(mob2, 100, 0x04)); // misc
        Assert.Equal(20, ThirdJobHooks2.Slow(mob2.Sc));
    }

    [Fact]
    public void OvercomingCrisisRaisesPatkSmatkAndMaxHpThenHeals()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var (patk, smatk, maxHp) = (p.Status.Patk, p.Status.Smatk, p.Status.MaxHp);
        p.Character.Hp = 1;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HyperNoviceSkills.HN_OVERCOMING_CRISIS, 5, env.Clock.NowMs, 0));
        Assert.Equal(patk + 15, p.Status.Patk); // 3 * lv
        Assert.Equal(smatk + 15, p.Status.Smatk);
        Assert.Equal(75000, HyperNoviceSkills.MaxHpFix(p.Sc)); // 15000 * lv
        Assert.True(p.Status.MaxHp > maxHp);
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
    }

    [Fact]
    public void MeteorStormBusterFallsAndQueuesMoreMeteors()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 20, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 10, HyperNoviceSkills.HN_METEOR_STORM_BUSTER, 10, env.Clock.NowMs, 0));
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead); // the first fall hits at once
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == HyperNoviceSkills.HN_METEOR_STORM_BUSTER);
        Assert.Equal(env.Data.Skills.Get(HyperNoviceSkills.HN_METEOR_STORM_BUSTER)!.UnitInterval, g.Limit); // the flag is the limit
        Assert.Equal(5, SkillTimers.Of(p).Count); // Duration1 2500 / Duration2 500
        env.Advance(3000);
        Assert.Empty(SkillTimers.Of(p));
        Assert.True(ThirdJobHooks2.IsFallingUnit(HyperNoviceSkills.HN_METEOR_STORM_BUSTER));
    }

    [Fact]
    public void GroundSkillsFailOnLandProtector()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        env.Map.Cells.SetCell(20, 10, MapCells.CellLandProtector, true);
        var impl = SkillImpls.Get(HyperNoviceSkills.HN_JACK_FROST_NOVA)!;
        env.Run(() => impl.CastEndPos2(env.Map, p, 20, 10, 5, env.Clock.NowMs, 0));
        Assert.True(impl.SkipConsume(p));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == HyperNoviceSkills.HN_JACK_FROST_NOVA);
    }

    [Fact]
    public void JackFrostNovaFieldKeepsHittingAndChills()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 20, 10);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 10, HyperNoviceSkills.HN_JACK_FROST_NOVA, 10, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == HyperNoviceSkills.HN_JACK_FROST_NOVA);
        Assert.True(mob.Sc.Has(HyperNoviceSc.Mistyfrost) || mob.IsDead);
        var hp = Combat.Hp(mob);
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void HellsDriveHitsAroundTheCaster()
    {
        var env = new SkillEnv();
        var p = Hyper(env, 10, 10);
        var near = env.AddMob("ORK_WARRIOR", 12, 10);
        var far = env.AddMob("ORK_WARRIOR", 30, 10);
        var (h1, h2) = (Combat.Hp(near), Combat.Hp(far));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, HyperNoviceSkills.HN_HELLS_DRIVE, 10, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(Combat.Hp(near) < h1 || near.IsDead);
        Assert.Equal(h2, Combat.Hp(far));
    }
}
