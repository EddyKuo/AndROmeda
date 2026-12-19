using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Inquisitor skills (Skills/InquisitorSkills.cs).</summary>
public sealed class InquisitorSkillTests
{
    private const short JobInquisitor = 4262;

    private static BattleUnit Side(Unit u, int pow = 0, int race = 0, int maxHp = 0) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, MaxHp = maxHp }, 99, race, 0, 1, 1);

    [Theory]
    [InlineData(InquisitorSkills.IQ_FIRST_BRAND, 5, 6000 + 500)]            // 1200 * 5 + 5 * POW
    [InlineData(InquisitorSkills.IQ_SECOND_FLAME, 5, 200 + 14500 + 900)]    // 200 + 2900 * 5 + 9 * POW
    [InlineData(InquisitorSkills.IQ_SECOND_FAITH, 5, 100 + 11500 + 500)]    // 100 + 2300 * 5 + 5 * POW
    [InlineData(InquisitorSkills.IQ_SECOND_JUDGEMENT, 5, 2000 + 2500 + 700)] // 2000 + 500 * 5 + 7 * POW
    [InlineData(InquisitorSkills.IQ_THIRD_PUNISH, 5, 450 + 9000 + 1000)]   // 450 + 1800 * 5 + 10 * POW
    [InlineData(InquisitorSkills.IQ_THIRD_CONSECRATION, 5, 6250 + 1000)]    // 1250 * 5 + 10 * POW
    [InlineData(InquisitorSkills.IQ_OLEUM_SANCTUM, 5, 500 + 10000 + 500)]   // 500 + 2000 * 5 + 5 * POW
    [InlineData(InquisitorSkills.IQ_EXPOSION_BLASTER, 5, 450 + 13000 + 1000)]
    [InlineData(InquisitorSkills.IQ_MASSIVE_F_BLASTER, 5, 12500 + 1500)]
    [InlineData(InquisitorSkills.IQ_BLAZING_FLAME_BLAST, 5, 2000 + 19000 + 1000)]
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 99);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, pow: 100), Side(p), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void BonusesFollowTheirConditions()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 99);
        var t = env.AddPlayer(11, 10, out _);
        int r = 100;
        SkillImpls.Get(InquisitorSkills.IQ_MASSIVE_F_BLASTER)!.CalculateSkillRatio(Side(p), Side(t, race: 6), 2, ref r, 0);
        Assert.Equal(5000 + 300, r); // + 150 * lv on demons
        r = 100;
        SkillImpls.Get(InquisitorSkills.IQ_THIRD_FLAME_BOMB)!.CalculateSkillRatio(Side(p, maxHp: 10000), Side(t), 1, ref r, 0);
        Assert.Equal(650 + 2000, r); // + 20 % of max HP
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, InquisitorSc.HolyOil, 100, 1, 10_000));
        r = 100;
        SkillImpls.Get(InquisitorSkills.IQ_EXPOSION_BLASTER)!.CalculateSkillRatio(Side(p), Side(t), 1, ref r, 0);
        Assert.Equal(450 + 2600 + 950, r);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.MassiveFBlaster, 100, 1, 10_000));
        r = 100;
        SkillImpls.Get(InquisitorSkills.IQ_BLAZING_FLAME_BLAST)!.CalculateSkillRatio(Side(p), Side(t), 1, ref r, 0);
        Assert.Equal(2000 + 3800 + 1500 + 400, r);
    }

    [Fact]
    public void BrandsGoOnAndComeOff()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 99);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => SkillImpls.Get(InquisitorSkills.IQ_SECOND_FLAME)!.ApplyAdditionalEffects(env.Map, p, mob, 1, env.Clock.NowMs, 0, DamageLevel.None));
        Assert.True(mob.Sc.Has(InquisitorSc.SecondBrand));
        env.Run(() => SkillImpls.Get(InquisitorSkills.IQ_THIRD_PUNISH)!.ApplyAdditionalEffects(env.Map, p, mob, 1, env.Clock.NowMs, 0, DamageLevel.None));
        Assert.False(mob.Sc.Has(InquisitorSc.SecondBrand));
        env.Run(() => SkillImpls.Get(InquisitorSkills.IQ_THIRD_PUNISH)!.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.Equal(5, p.SkillState.SpiritBall); // thirdpunish.cpp: 5 spheres
    }

    [Fact]
    public void FaithStatusesChangeTheStatsAndEndEachOther()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 200);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        var (patk, res, hp, amotion, ph) = (p.Status.Patk, p.Status.Res, p.Status.MaxHp, p.Status.Amotion, p.Status.Bonus.PerfectHit);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.PowerfulFaith, 100, 5, 60_000));
        var pf = p.Sc.Get(InquisitorSc.PowerfulFaith)!;
        Assert.Equal((30, 15), (pf.Val2, pf.Val3)); // status.cpp:12808-12811
        Assert.Equal(patk + 15, p.Status.Patk);
        Assert.Equal(30, InquisitorSkills.Watk(p.Sc));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.FirmFaith, 100, 5, 60_000));
        Assert.False(p.Sc.Has(InquisitorSc.PowerfulFaith)); // EndOnStart
        Assert.Equal(patk, p.Status.Patk);
        Assert.Equal(res + 40, p.Status.Res); // 8 * 5
        Assert.True(p.Status.MaxHp > hp); // + 10 %
        Assert.Equal(10, InquisitorSkills.MaxHpRate(p.Sc));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.SincereFaith, 100, 5, 60_000));
        Assert.False(p.Sc.Has(InquisitorSc.FirmFaith));
        Assert.Equal(ph + 20, p.Status.Bonus.PerfectHit); // 4 * 5
        Assert.Equal(30, InquisitorSkills.FixAspd(p.Sc)); // (1 + 5) / 2 ASPD
        Assert.True(p.Status.Amotion < amotion);
    }

    [Fact]
    public void FaithStagesGateTheBrandSkills()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 200);
        var mob = env.AddMob("GOLEM", 11, 10);
        var second = SkillImpls.Get(InquisitorSkills.IQ_SECOND_FAITH)!;
        var flame = SkillImpls.Get(InquisitorSkills.IQ_THIRD_FLAME_BOMB)!;
        Assert.False(second.CheckCastBegin(env.Map, p, 1));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.FirstFaithPower, 100, 1, 60_000));
        Assert.True(second.CheckCastBegin(env.Map, p, 1));
        Assert.False(flame.CheckCastBegin(env.Map, p, 1));
        Assert.False(InquisitorSkills.FaithStage(p.Sc, InquisitorSkills.IQ_SECOND_JUDGEMENT));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, InquisitorSc.ThirdExorFlame, 100, 1, 60_000));
        Assert.False(p.Sc.Has(InquisitorSc.FirstFaithPower)); // EndOnStart
        Assert.True(flame.CheckCastBegin(env.Map, p, 1));
        Assert.True(InquisitorSkills.FaithStage(p.Sc, InquisitorSkills.IQ_SECOND_JUDGEMENT));
        // the target's brand (skill.cpp:4724-4735)
        Assert.Equal(SkillFail.Level, second.CheckTarget(p, mob));
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, InquisitorSc.FirstBrand, 100, 1, 60_000));
        Assert.Null(second.CheckTarget(p, mob));
        Assert.Equal(SkillFail.Level, flame.CheckTarget(p, mob));
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, InquisitorSc.SecondBrand, 100, 1, 60_000));
        Assert.False(mob.Sc.Has(InquisitorSc.FirstBrand));
        Assert.Null(flame.CheckTarget(p, mob));
        // the Sura spheres (skill.cpp:10021-10041)
        Assert.Equal(0, InquisitorSkills.SuraSpheres(p.Sc, SuraSkills.SR_TIGERCANNON, 2));
        Assert.Equal(2, InquisitorSkills.SuraSpheres(p.Sc, SuraSkills.SR_RAMPAGEBLASTER, 2));
    }

    [Fact]
    public void HolyOilAndWillOfFaith()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobInquisitor, baseLv: 200);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, InquisitorSc.HolyOil, 100, 5, 60_000));
        Assert.Equal(1150, InquisitorSkills.TargetDamage(mob, 1000, 0x41)); // ranged weapon: + 15 %
        Assert.Equal(1000, InquisitorSkills.TargetDamage(mob, 1000, 0x11)); // melee
        p.Skills[InquisitorSkills.IQ_WILL_OF_FAITH] = 10;
        var s = new StatusData { Weapon = 12 };
        InquisitorSkills.CalcPlayer(p, s);
        Assert.Equal(12, s.Bonus.RightWeapon.AddRace[6]); // demons
        Assert.Equal(10, s.Bonus.SubRace[1]); // undead
    }
}
