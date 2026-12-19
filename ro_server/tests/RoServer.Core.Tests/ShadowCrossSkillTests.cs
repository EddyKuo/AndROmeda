using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Shadow Cross skills (Skills/ShadowCrossSkills.cs). Expected values follow rathena src/map/skills/thief/*.cpp,
/// status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class ShadowCrossSkillTests
{
    private const short JobShadowCross = 4254;
    private const int RcFormless = 0, RcDemihuman = 7;

    private static Player ShadowCross(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobShadowCross, baseLv: 200, dex: 99);
        // the whole inherited tree, so player_skillup_limit places the tree at Shadow Cross
        foreach (var (id, e) in env.Data.SkillTree.Of(JobShadowCross))
            p.Skills[id] = e.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int race = RcFormless) =>
        new(u, BlType.Pc, new StatusData { Pow = pow }, level, race, 0, 1, 1);

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (ShadowCrossSkills.SHC_SHADOW_EXCEED, "SHC_SHADOW_EXCEED"), (ShadowCrossSkills.SHC_DANCING_KNIFE, "SHC_DANCING_KNIFE"),
                     (ShadowCrossSkills.SHC_SAVAGE_IMPACT, "SHC_SAVAGE_IMPACT"), (ShadowCrossSkills.SHC_SHADOW_SENSE, "SHC_SHADOW_SENSE"),
                     (ShadowCrossSkills.SHC_ETERNAL_SLASH, "SHC_ETERNAL_SLASH"), (ShadowCrossSkills.SHC_POTENT_VENOM, "SHC_POTENT_VENOM"),
                     (ShadowCrossSkills.SHC_SHADOW_STAB, "SHC_SHADOW_STAB"), (ShadowCrossSkills.SHC_IMPACT_CRATER, "SHC_IMPACT_CRATER"),
                     (ShadowCrossSkills.SHC_ENCHANTING_SHADOW, "SHC_ENCHANTING_SHADOW"),
                     (ShadowCrossSkills.SHC_FATAL_SHADOW_CROW, "SHC_FATAL_SHADOW_CROW"), (ShadowCrossSkills.SHC_CROSS_SLASH, "SHC_CROSS_SLASH"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(ShadowCrossSc.ShadowExceed, sc.IdOf("SHADOW_EXCEED"));
        Assert.Equal(ShadowCrossSc.DancingKnife, sc.IdOf("DANCING_KNIFE"));
        Assert.Equal(ShadowCrossSc.PotentVenom, sc.IdOf("POTENT_VENOM"));
        Assert.Equal(ShadowCrossSc.ESlashCount, sc.IdOf("E_SLASH_COUNT"));
        Assert.Equal(ShadowCrossSc.ShadowWeapon, sc.IdOf("SHADOW_WEAPON"));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio.
    [Theory]
    [InlineData(ShadowCrossSkills.SHC_DANCING_KNIFE, 5, 10, RcFormless, false, 2100)] // 1000 + 50
    [InlineData(ShadowCrossSkills.SHC_SAVAGE_IMPACT, 10, 10, RcFormless, false, 2700)] // 1300 + 50
    [InlineData(ShadowCrossSkills.SHC_SAVAGE_IMPACT, 10, 10, RcFormless, true, 3340)] // + 300 + 20
    [InlineData(ShadowCrossSkills.SHC_ETERNAL_SLASH, 5, 10, RcFormless, true, 4260)] // 1500 + 20 + 600 + 10
    [InlineData(ShadowCrossSkills.SHC_SHADOW_STAB, 5, 0, RcFormless, false, 6500)] // 3250
    [InlineData(ShadowCrossSkills.SHC_IMPACT_CRATER, 5, 0, RcFormless, false, 2000)] // 1000
    [InlineData(ShadowCrossSkills.SHC_FATAL_SHADOW_CROW, 5, 10, RcDemihuman, false, 14700)] // 6500 + 100 + 750
    [InlineData(ShadowCrossSkills.SHC_CROSS_SLASH, 10, 10, RcFormless, true, 7340)] // 3000 + 50 + 600 + 20
    public void Ratios(int skillId, int lv, int pow, int race, bool exceed, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        if (exceed) env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, ShadowCrossSc.ShadowExceed, 100, 1, 60000));
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(mob, 200, pow), Side(mob, 99, race: race), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void ShadowSenseAndCritRules()
    {
        var env = new SkillEnv();
        var p = ShadowCross(env, 10, 10);
        Assert.Equal(10, SkillTree.Check(p, ShadowCrossSkills.SHC_SHADOW_SENSE));
        var s = new StatusData();
        p.Status.Weapon = 1; // W_DAGGER
        ShadowCrossSkills.CalcPlayer(p, s);
        Assert.Equal((100, 500), (s.Flee, s.Cri)); // 10 * 10, 100 + 40 * 10
        s = new StatusData();
        p.Status.Weapon = 16; // W_KATAR
        ShadowCrossSkills.CalcPlayer(p, s);
        Assert.Equal(250, s.Cri); // 50 + 20 * 10
        Assert.Equal(125, ShadowCrossSkills.Critical(ShadowCrossSkills.SHC_IMPACT_CRATER, p, 250));
        p.Status.Weapon = 1;
        Assert.Null(ShadowCrossSkills.Critical(ShadowCrossSkills.SHC_IMPACT_CRATER, p, 250));
        Assert.Equal(125, ShadowCrossSkills.Critical(ShadowCrossSkills.SHC_CROSS_SLASH, p, 250));
        Assert.Equal(250, ShadowCrossSkills.Critical(0, p, 250));
        Assert.True(ShadowCrossSkills.ShortRange(ShadowCrossSkills.SHC_FATAL_SHADOW_CROW));
    }

    [Fact]
    public void PotentVenomPiercesRes()
    {
        var env = new SkillEnv();
        var p = ShadowCross(env, 10, 10);
        env.Run(() => SkillImpls.Get(ShadowCrossSkills.SHC_POTENT_VENOM)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        Assert.Equal(20, p.Sc.Get(ShadowCrossSc.PotentVenom)!.Val2); // 2 * lv
        Assert.Equal(20, CardinalSkills.IgnoreRes(new BattleUnit(p, BlType.Pc, p.Status, 200, 7, 0, 1, 1), RcFormless));
    }

    [Fact]
    public void EternalSlashCountsUpToFive()
    {
        var env = new SkillEnv();
        var p = ShadowCross(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        var impl = SkillImpls.Get(ShadowCrossSkills.SHC_ETERNAL_SLASH)!;
        for (var i = 0; i < 7; i++)
            env.Run(() => impl.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal(5, p.Sc.Get(ShadowCrossSc.ESlashCount)!.Val1);
        var d = new DamageData { Div = 1 };
        impl.ModifyDamageData(d, new BattleUnit(p, BlType.Pc, p.Status, 200, 7, 0, 1, 1), Side(mob, 99), 5);
        Assert.Equal(5, d.Div);
    }

    [Fact]
    public void DancingKnifeHitsAroundTheCasterEachTick()
    {
        var env = new SkillEnv();
        var p = ShadowCross(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        var hp = mob.Hp;
        env.Run(() => SkillImpls.Get(ShadowCrossSkills.SHC_DANCING_KNIFE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var sce = p.Sc.Get(ShadowCrossSc.DancingKnife)!;
        Assert.True(sce.Val4 > 0); // tick / 300 hits
        Assert.Equal(300, env.Run(() => ShadowCrossSkills.Tick(env.Map, p, sce, env.Clock.NowMs)));
        env.Advance(1000);
        Assert.True(mob.Hp < hp || mob.IsDead);
    }
}
