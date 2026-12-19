using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>SC_SITDOWN_FORCE, self SC_GRAVITATION, the Taekwon rest and the Nibelungen regen (Units/Sitting.cs, Status/NaturalHeal.cs).</summary>
public sealed class SittingRestTests
{
    private static int Sc(SkillEnv env, string name) => env.Data.StatusChanges.IdOf(name);

    [Fact]
    public void SitdownForceKeepsThePlayerDownUntilItEnds()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        var force = Sc(env, "SITDOWN_FORCE");
        Assert.True(force >= 0);
        env.Run(() => StatusChange.Start(env.Map, p, p, force, 10000, 1, 0, 0, 0, 3000));
        Assert.True(Sitting.IsSitting(p));
        env.Run(() => Sitting.StandUp(env.Map, p));
        Assert.True(Sitting.IsSitting(p)); // pc_setstand fails while the status runs
        env.Run(() => StatusChange.End(env.Map, p, force));
        Assert.False(Sitting.IsSitting(p));
    }

    [Fact]
    public void GravitationHasNoRenewalStatus()
    {
        // db/re/status.yml has no SC_GRAVITATION: it never starts in Renewal, so its sitting block never applies
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        var grav = Sc(env, "GRAVITATION");
        Assert.False(env.Run(() => StatusChange.Start(env.Map, p, p, grav, 10000, 1, 0, SkillFlag.BctSelf, 0, 5000)));
    }

    private static Player Taekwon(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: 4046 /* JOB_TAEKWON */, baseLv: 99);
        p.Skills[422 /* TK_HPTIME */] = 10;
        p.Skills[423 /* TK_SPTIME */] = 10;
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    [Fact]
    public void TwoTaekwonSittingTogetherRest()
    {
        var env = new SkillEnv();
        var a = Taekwon(env, 10, 10);
        var b = Taekwon(env, 11, 10);
        env.Run(() => Sitting.SitDown(env.Map, a));
        Assert.False(a.SkillState.Rest); // alone
        Assert.Equal((0, 0), NaturalHeal.SitValues(a));
        env.Run(() => Sitting.SitDown(env.Map, b));
        Assert.True(a.SkillState.Rest);
        Assert.True(b.SkillState.Rest);
        var (hp, sp) = NaturalHeal.SitValues(a);
        Assert.Equal(10 * 30 + 10 * a.Status.MaxHp / 500, hp);
        Assert.Equal(10 * 3 + 10 * a.Status.MaxSp / 500, sp);
        env.Run(() => Sitting.StandUp(env.Map, b));
        Assert.False(a.SkillState.Rest);
        Assert.False(b.SkillState.Rest);
    }

    [Fact]
    public void NibelungenDoublesOneRegen()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        env.Run(() => StatusChange.Start(env.Map, p, p, BardSc.Nibelungen, 10000, 1, 0, 0, 0, 5000));
        p.Sc.Get(BardSc.Nibelungen)!.Val2 = BardSkills.RingNblHpRegen;
        var r = NaturalHeal.Rates(p, env.Data.StatusChanges, (1, 1, 0, 0));
        Assert.Equal(200, r.RateHp);
        Assert.Equal(100, r.RateSp);
        p.Sc.Get(BardSc.Nibelungen)!.Val2 = BardSkills.RingNblSpRegen;
        r = NaturalHeal.Rates(p, env.Data.StatusChanges, (1, 1, 0, 0));
        Assert.Equal(100, r.RateHp);
        Assert.Equal(200, r.RateSp);
    }

    [Fact]
    public void DevotionRdamageIsOffByDefault()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        Assert.Null(env.Run(() => RoServer.Core.Battle.StatusDamage.CheckDevotion(env.Map, p)));
    }
}
