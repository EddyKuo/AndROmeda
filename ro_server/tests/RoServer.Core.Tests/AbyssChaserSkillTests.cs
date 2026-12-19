using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Abyss Chaser skills (Skills/AbyssChaserSkills.cs).</summary>
public sealed class AbyssChaserSkillTests
{
    private const short JobAbyssChaser = 4260;

    private static BattleUnit Side(Unit u, int pow = 0, int con = 0, int spl = 0, int race = 0) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, Con = con, Spl = spl, Race = race }, 99, race, 0, 1, 1);

    [Theory]
    [InlineData(AbyssChaserSkills.ABC_ABYSS_DAGGER, 5, 350 + 7000 + 500)]
    [InlineData(AbyssChaserSkills.ABC_UNLUCKY_RUSH, 5, 100 + 1500 + 500)]
    [InlineData(AbyssChaserSkills.ABC_CHAIN_REACTION_SHOT, 5, 4250 + 1500)]
    [InlineData(AbyssChaserSkills.ABC_CHAIN_REACTION_SHOT_ATK, 4, 11500 + 1500)]
    [InlineData(AbyssChaserSkills.ABC_CHAIN_REACTION_SHOT_ATK, 5, 950 + 13250 + 1500)]
    [InlineData(AbyssChaserSkills.ABC_DEFT_STAB, 5, 700 + 2750 + 700)]
    [InlineData(AbyssChaserSkills.ABC_FRENZY_SHOT, 5, 350 + 4125 + 1500)]
    [InlineData(AbyssChaserSkills.ABC_FROM_THE_ABYSS_ATK, 5, 150 + 3250 + 500)]
    [InlineData(AbyssChaserSkills.ABC_HIT_AND_SLIDING, 5, 17500 + 500)]
    [InlineData(AbyssChaserSkills.ABC_CHASING_BREAK, 5, 1550 + 2250 + 500)]
    [InlineData(AbyssChaserSkills.ABC_CHASING_SHOT, 5, 1750 + 4250 + 500)]
    [InlineData(AbyssChaserSkills.ABC_ABYSS_FLAME, 5, 4100 + 1000)]
    [InlineData(AbyssChaserSkills.ABC_ABYSS_FLAME_ATK, 5, 2500 + 1000)]
    [InlineData(AbyssChaserSkills.ABC_ABYSS_SQUARE, 5, 4500 + 500)]
    [InlineData(AbyssChaserSkills.ABC_ABYSS_STRIKE, 5, 13250 + 1000)]
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(mob, pow: 100, con: 100, spl: 100), Side(mob), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void ChasingAndRaceBonuses()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobAbyssChaser, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        var r = 100;
        SkillImpls.Get(AbyssChaserSkills.ABC_ABYSS_STRIKE)!.CalculateSkillRatio(Side(p), Side(mob, race: 6), 1, ref r, 0);
        Assert.Equal(2650 + 200, r); // demons
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, AbyssChaserSc.Chasing, 100, 1, 60_000));
        r = 100;
        SkillImpls.Get(AbyssChaserSkills.ABC_UNLUCKY_RUSH)!.CalculateSkillRatio(Side(p), Side(mob), 2, ref r, 0);
        Assert.Equal(100 + 600 + 5000, r);
        var d = new DamageData { Div = 1 };
        SkillImpls.Get(AbyssChaserSkills.ABC_CHASING_BREAK)!.ModifyDamageData(d, Side(p), Side(mob), 1);
        Assert.Equal(7, d.Div);
        Assert.True(AbyssChaserSkills.ShortRangeSkill(AbyssChaserSkills.ABC_CHASING_BREAK));
    }

    [Fact]
    public void AbyssForceWeaponMakesAndRefillsSpheres()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobAbyssChaser, baseLv: 99);
        env.Run(() => SkillImpls.Get(AbyssChaserSkills.ABC_FROM_THE_ABYSS)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(AbyssChaserSc.AbyssForceWeapon));
        Assert.Equal(AbyssChaserSkills.MaxAbyssBall, p.SkillState.AbyssBall);
        env.Run(() => AbyssChaserSkills.DelAbyssBall(env.Map, p, 3));
        Assert.Equal(2, p.SkillState.AbyssBall);
        env.Advance(UnitSkill.Time2(env.Map, AbyssChaserSkills.ABC_FROM_THE_ABYSS, 5) + 100);
        Assert.Equal(3, p.SkillState.AbyssBall); // one back per interval
        env.Run(() => StatusChange.End(env.Map, p, AbyssChaserSc.AbyssForceWeapon));
        Assert.Equal(0, p.SkillState.AbyssBall);
    }

    [Fact]
    public void AbyssSlayerAndShadowStrip()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobAbyssChaser, baseLv: 99);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        var (patk, smatk, hit) = (p.Status.Patk, p.Status.Smatk, p.Status.Hit);
        env.Run(() => SkillImpls.Get(AbyssChaserSkills.ABC_ABYSS_SLAYER)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal((patk + 20, smatk + 20, hit + 200), (p.Status.Patk, p.Status.Smatk, p.Status.Hit));
        // a player with no shadow gear cannot be stripped (status.cpp:10434-10452)
        var t = env.AddPlayer(11, 10, out _);
        Assert.False(env.Run(() => StatusChange.ScStart1(env.Map, p, t, AbyssChaserSc.ShadowStrip, 100, 1, 10_000)));
        // a monster loses 25 % RES and MRES
        var s = new StatusData { Res = 100, Mres = 40 };
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, AbyssChaserSc.ShadowStrip, 100, 1, 10_000));
        AbyssChaserSkills.Derived(mob.Sc, s, isPc: false);
        Assert.Equal((75, 30), (s.Res, s.Mres));
    }

    [Fact]
    public void Masteries()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobAbyssChaser, baseLv: 99);
        p.Skills[AbyssChaserSkills.ABC_DAGGER_AND_BOW_M] = 10;
        p.Skills[AbyssChaserSkills.ABC_MAGIC_SWORD_M] = 3;
        var s = new StatusData { Weapon = 1 }; // dagger
        AbyssChaserSkills.CalcPlayer(p, s);
        Assert.Equal((10, 15, 20), (s.Bonus.RightWeapon.AddSize[0], s.Bonus.RightWeapon.AddSize[1], s.Bonus.RightWeapon.AddSize[2]));
        Assert.Equal(5, s.Bonus.MagicAddSize[2]);
    }
}
