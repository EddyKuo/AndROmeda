using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Sky Emperor skills (Skills/SkyEmperorSkills.cs). Expected values follow rathena src/map/skills/taekwon/*.cpp,
/// skill.cpp, battle.cpp and db/re/status.yml (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class SkyEmperorSkillTests
{
    private const short JobSkyEmperor = 4302;

    private static Player Emperor(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobSkyEmperor, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['S', 'K', 'E', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        p.Skills[SkyEmperorSkills.SKE_SKY_MASTERY] = 10;
        env.Run(() => StatusNotify.Recalc(p, env.Data)); // the tree is not built: the test learns the skills directly
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, Player? p = null, int race = 2) =>
        new(u, BlType.Pc, new StatusData(), level, race, 0, 1, 1, 0, p);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (SkyEmperorSkills.SKE_SKY_MASTERY, "SKE_SKY_MASTERY"), (SkyEmperorSkills.SKE_RISING_SUN, "SKE_RISING_SUN"),
                     (SkyEmperorSkills.SKE_NOON_BLAST, "SKE_NOON_BLAST"), (SkyEmperorSkills.SKE_SUNSET_BLAST, "SKE_SUNSET_BLAST"),
                     (SkyEmperorSkills.SKE_RISING_MOON, "SKE_RISING_MOON"), (SkyEmperorSkills.SKE_MIDNIGHT_KICK, "SKE_MIDNIGHT_KICK"),
                     (SkyEmperorSkills.SKE_DAWN_BREAK, "SKE_DAWN_BREAK"), (SkyEmperorSkills.SKE_TWINKLING_GALAXY, "SKE_TWINKLING_GALAXY"),
                     (SkyEmperorSkills.SKE_STAR_BURST, "SKE_STAR_BURST"), (SkyEmperorSkills.SKE_STAR_CANNON, "SKE_STAR_CANNON"),
                     (SkyEmperorSkills.SKE_ALL_IN_THE_SKY, "SKE_ALL_IN_THE_SKY"), (SkyEmperorSkills.SKE_ENCHANTING_SKY, "SKE_ENCHANTING_SKY"),
                     (SkyEmperorSkills.SKE_SKY_SUN, "SKE_SKY_SUN"), (SkyEmperorSkills.SKE_SKY_MOON, "SKE_SKY_MOON"),
                     (SkyEmperorSkills.SKE_STAR_LIGHT_KICK, "SKE_STAR_LIGHT_KICK"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(SkyEmperorSc.RisingSun, sc.IdOf("RISING_SUN"));
        Assert.Equal(SkyEmperorSc.SunsetSun, sc.IdOf("SUNSET_SUN"));
        Assert.Equal(SkyEmperorSc.DawnMoon, sc.IdOf("DAWN_MOON"));
        Assert.Equal(SkyEmperorSc.SkyEnchant, sc.IdOf("SKY_ENCHANT"));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio; Sky Mastery 10, POW 0.
    [Theory]
    [InlineData(SkyEmperorSkills.SKE_RISING_SUN, 7500)] // 500 + 3000 + 250
    [InlineData(SkyEmperorSkills.SKE_NOON_BLAST, 19500)] // 1750 + 7750 + 250
    [InlineData(SkyEmperorSkills.SKE_SUNSET_BLAST, 7900)] // 1200 + 2500 + 250
    [InlineData(SkyEmperorSkills.SKE_RISING_MOON, 6400)] // 700 + 2250 + 250
    [InlineData(SkyEmperorSkills.SKE_MIDNIGHT_KICK, 19200)] // 850 + 8500 + 250
    [InlineData(SkyEmperorSkills.SKE_DAWN_BREAK, 10500)] // 750 + 4250 + 250
    [InlineData(SkyEmperorSkills.SKE_SKY_SUN, 17700)] // 250 + 8250 + 7 * 10 * 5
    [InlineData(SkyEmperorSkills.SKE_SKY_MOON, 8400)] // 1250 + 2500 + 9 * 10 * 5
    [InlineData(SkyEmperorSkills.SKE_STAR_LIGHT_KICK, 3300)] // 400 + 1000 + 250
    [InlineData(SkyEmperorSkills.SKE_ALL_IN_THE_SKY, 6250)] // 250 + 6000, no RE_LVL_DMOD
    public void Ratios(int skillId, int expected)
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(expected, Ratio(skillId, Side(p, 200, p), Side(mob, 99), 5));
    }

    [Fact]
    public void MoonStepsRaiseTheKicks()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SkyEmperorSc.MidnightMoon, 100, 5, 10000));
        Assert.Equal(24100, Ratio(SkyEmperorSkills.SKE_MIDNIGHT_KICK, Side(p, 200, p), Side(mob, 99), 5)); // + 950 + 1500
        Assert.Equal(10500, Ratio(SkyEmperorSkills.SKE_DAWN_BREAK, Side(p, 200, p), Side(mob, 99), 5));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SkyEmperorSc.SkyEnchant, 100, 1, 10000));
        Assert.Equal(12900, Ratio(SkyEmperorSkills.SKE_DAWN_BREAK, Side(p, 200, p), Side(mob, 99), 5)); // + 200 + 1000
    }

    [Fact]
    public void RisingSunStepsThroughNoonAndSunset()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var impl = SkillImpls.Get(SkyEmperorSkills.SKE_RISING_SUN)!;
        env.Run(() => impl.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.RisingSun));
        env.Run(() => impl.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.NoonSun));
        Assert.False(p.Sc.Has(SkyEmperorSc.RisingSun)); // EndOnStart
        env.Run(() => impl.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.SunsetSun));
        Assert.False(p.Sc.Has(SkyEmperorSc.NoonSun));
        // a moon cannot start during the sun (status.yml Fail)
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SkyEmperorSc.RisingSun, 100, 1, 10000));
        env.Run(() => SkillImpls.Get(SkyEmperorSkills.SKE_RISING_MOON)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(SkyEmperorSc.RisingMoon));
    }

    [Fact]
    public void RisingMoonStepsAndHitsAround()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var hp = Combat.Hp(mob);
        var impl = SkillImpls.Get(SkyEmperorSkills.SKE_RISING_MOON)!;
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.RisingMoon));
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.MidnightMoon));
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.DawnMoon));
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void FinishersNeedTheirStep()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        bool Begin(int id) => env.Run(() => SkillImpls.Get(id)!.CheckCastBegin(env.Map, p, 1));
        Assert.False(Begin(SkyEmperorSkills.SKE_NOON_BLAST));
        Assert.False(Begin(SkyEmperorSkills.SKE_SUNSET_BLAST));
        Assert.False(Begin(SkyEmperorSkills.SKE_MIDNIGHT_KICK));
        Assert.False(Begin(SkyEmperorSkills.SKE_DAWN_BREAK));
        Assert.True(Begin(SkyEmperorSkills.SKE_SKY_MOON));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SkyEmperorSc.NoonSun, 100, 1, 10000));
        Assert.True(Begin(SkyEmperorSkills.SKE_NOON_BLAST));
        Assert.True(Begin(SkyEmperorSkills.SKE_SUNSET_BLAST));
        Assert.True(SkyEmperorSkills.NoCritical(p, SkyEmperorSkills.SKE_SUNSET_BLAST));
        Assert.False(SkyEmperorSkills.NoCritical(p, SkyEmperorSkills.SKE_NOON_BLAST));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkyEmperorSkills.SKE_ENCHANTING_SKY, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SkyEmperorSc.SkyEnchant));
        Assert.False(p.Sc.Has(SkyEmperorSc.NoonSun)); // EndOnStart
        Assert.True(Begin(SkyEmperorSkills.SKE_DAWN_BREAK));
        Assert.False(SkyEmperorSkills.NoCritical(p, SkyEmperorSkills.SKE_SUNSET_BLAST));
    }

    [Fact]
    public void AllInTheSkyHitsThreeTimesOnDemihumansAndMovesTheCaster()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var impl = SkillImpls.Get(SkyEmperorSkills.SKE_ALL_IN_THE_SKY)!;
        var d = new DamageData { Div = 1 };
        impl.ModifyDamageData(d, Side(p, 200, p), Side(p, 99, race: 7), 5);
        Assert.Equal(3, d.Div);
        d = new DamageData { Div = 1 };
        impl.ModifyDamageData(d, Side(p, 200, p), Side(p, 99, race: 3), 5);
        Assert.Equal(1, d.Div);
        var other = env.AddPlayer(14, 10, out _, baseLv: 200);
        other.Character.Ap = 50;
        env.Run(() => impl.CastEndDamageId(env.Map, p, other, 1, env.Clock.NowMs, 0));
        Assert.Equal(0, other.Character.Ap);
        Assert.Equal((14, 10), (p.X, p.Y));
        Assert.True(SkyEmperorSkills.ShortRange(SkyEmperorSkills.SKE_STAR_LIGHT_KICK));
    }

    [Fact]
    public void StarLightKickStepsNextToTheTarget()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SkyEmperorSkills.SKE_STAR_LIGHT_KICK, 5, env.Clock.NowMs, 0));
        Assert.Equal((14, 10), (p.X, p.Y));
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }
    // Level 200, Sky Mastery 10, POW 0, level 5: RE_LVL_DMOD(100) doubles the ratio.
    [Theory]
    [InlineData(SkyEmperorSkills.SKE_TWINKLING_GALAXY, 6800)] // 250 + 3000 + 10 * 3 * 5
    [InlineData(SkyEmperorSkills.SKE_STAR_BURST, 5300)] // 500 + 2000 + 150
    [InlineData(SkyEmperorSkills.SKE_STAR_CANNON, 7300)] // 150 + 3250 + 10 * 5 * 5
    public void GalaxyRatios(int skillId, int expected)
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(expected, Ratio(skillId, Side(p, 200, p), Side(mob, 99), 5));
    }

    private static List<SkillUnitGroup> GroupsOf(SkillEnv env, int skillId) =>
        SkillUnits.Groups(env.Map).Where(g => g.SkillId == skillId).ToList();

    [Fact]
    public void TwinklingGalaxyPlacesItsFieldAndStars()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var hp = Combat.Hp(mob);
        // a self skill with a unit is placed on the caster (skill.cpp:4442-4445)
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkyEmperorSkills.SKE_TWINKLING_GALAXY, 5, env.Clock.NowMs, 0));
        Assert.Single(GroupsOf(env, SkyEmperorSkills.SKE_TWINKLING_GALAXY));
        Assert.Equal(3500 / 500 - 1, SkillTimers.Of(p).Count(e => e.SkillId == SkyEmperorSkills.SKE_TWINKLING_GALAXY)); // time / interval; the first is due now and has run
        env.Advance(4000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead); // the stars fall on random cells within the unit range 4
    }

    [Fact]
    public void StarBurstNeedsAGalaxyAndUsesItUp()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        var burst = SkillImpls.Get(SkyEmperorSkills.SKE_STAR_BURST)!;
        Assert.Equal((SkillFail)102, burst.CheckTarget(p, mob)); // USESKILL_FAIL_NEED_TWINKLING_GALAXY
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkyEmperorSkills.SKE_TWINKLING_GALAXY, 5, env.Clock.NowMs, 0));
        Assert.Null(burst.CheckTarget(p, mob));
        var hp = Combat.Hp(mob);
        env.Run(() => burst.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Empty(GroupsOf(env, SkyEmperorSkills.SKE_TWINKLING_GALAXY));
        Assert.DoesNotContain(SkillTimers.Of(p), e => e.SkillId == SkyEmperorSkills.SKE_TWINKLING_GALAXY);
        var sce = mob.Sc.Get(SkyEmperorSc.StarBurst);
        Assert.NotNull(sce);
        Assert.Equal((5, p.Id), (sce.Val1, sce.Val2));
        env.Advance(1500); // a Star Burst unit every 300 ms on the target (status.cpp:15207-15223)
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
        // without a galaxy: USESKILL_FAIL_LEVEL, nothing happens
        var other = env.AddMob("ORK_WARRIOR", 14, 10);
        env.Run(() => burst.CastEndDamageId(env.Map, p, other, 5, env.Clock.NowMs, 0));
        Assert.False(other.Sc.Has(SkyEmperorSc.StarBurst));
    }

    [Fact]
    public void StarBurstStatusValues()
    {
        int v4 = 0, tt = 0;
        SkyEmperorSkills.StartValues(SkyEmperorSc.StarBurst, ref v4, 4500, ref tt);
        Assert.Equal((4200, 300), (v4, tt)); // val4 = tick - interval
    }

    [Fact]
    public void StarCannonTurnsTheGalaxyIntoACannonField()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var cannon = SkillImpls.Get(SkyEmperorSkills.SKE_STAR_CANNON)!;
        Assert.Equal((SkillFail)102, cannon.CheckTarget(p, p));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkyEmperorSkills.SKE_TWINKLING_GALAXY, 5, env.Clock.NowMs, 0));
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkyEmperorSkills.SKE_STAR_CANNON, 5, env.Clock.NowMs, 0));
        Assert.Empty(GroupsOf(env, SkyEmperorSkills.SKE_TWINKLING_GALAXY));
        Assert.Single(GroupsOf(env, SkyEmperorSkills.SKE_STAR_CANNON));
        Assert.DoesNotContain(SkillTimers.Of(p), e => e.SkillId == SkyEmperorSkills.SKE_TWINKLING_GALAXY);
        Assert.Equal(2500 / 500 - 1, SkillTimers.Of(p).Count(e => e.SkillId == SkyEmperorSkills.SKE_STAR_CANNON)); // the first ran at once
        env.Advance(3000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void WarBookMasteryAddsHitWithABook()
    {
        var env = new SkillEnv();
        var p = Emperor(env, 10, 10);
        var s = new StatusData { Weapon = 15 }; // W_BOOK
        SkyEmperorSkills.CalcPlayer(p, s);
        Assert.Equal(env.Data.Skills.Get(SkyEmperorSkills.SKE_WAR_BOOK_MASTERY)!.MaxLevel * 3, s.Hit); // status.cpp:4508-4509
        var bare = new StatusData();
        SkyEmperorSkills.CalcPlayer(p, bare);
        Assert.Equal(0, bare.Hit);
    }
}
