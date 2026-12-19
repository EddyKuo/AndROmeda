using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Soul Ascetic skills (Skills/SoulAsceticSkills.cs) and the soul spheres they share with Soul Reaper (SoulBalls).
/// Expected values follow rathena src/map/skills/taekwon/talisman*.cpp, soulgathering.cpp, exorcismofmalicioussoul.cpp,
/// circleofdirectionsandelementals.cpp, soulofheavenandearth.cpp, totemoftutelary.cpp, skill.cpp, status.cpp and
/// db/re/status.yml (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class SoulAsceticSkillTests
{
    private const short JobSoulAscetic = 4303; // JOB_SOUL_ASCETIC (mmo.hpp:1086)

    private static Player Ascetic(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobSoulAscetic, baseLv: 200);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['S', 'O', 'A', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        p.Skills[SoulAsceticSkills.SOA_TALISMAN_MASTERY] = 10;
        p.Skills[SoulAsceticSkills.SOA_SOUL_MASTERY] = 10;
        env.Run(() => StatusNotify.Recalc(p, env.Data)); // the tree is not built: the test learns the skills directly
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, Player? p = null) =>
        new(u, BlType.Pc, new StatusData(), level, 2, 0, 1, 1, 0, p);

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
                     (SoulAsceticSkills.SOA_TALISMAN_MASTERY, "SOA_TALISMAN_MASTERY"), (SoulAsceticSkills.SOA_SOUL_MASTERY, "SOA_SOUL_MASTERY"),
                     (SoulAsceticSkills.SOA_TALISMAN_OF_PROTECTION, "SOA_TALISMAN_OF_PROTECTION"),
                     (SoulAsceticSkills.SOA_SOUL_GATHERING, "SOA_SOUL_GATHERING"), (SoulAsceticSkills.SOA_TOTEM_OF_TUTELARY, "SOA_TOTEM_OF_TUTELARY"),
                     (SoulAsceticSkills.SOA_EXORCISM_OF_MALICIOUS_SOUL, "SOA_EXORCISM_OF_MALICIOUS_SOUL"),
                     (SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE, "SOA_TALISMAN_OF_BLACK_TORTOISE"),
                     (SoulAsceticSkills.SOA_SOUL_OF_HEAVEN_AND_EARTH, "SOA_SOUL_OF_HEAVEN_AND_EARTH"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(SoulAsceticSc.TalismanOfProtection, sc.IdOf("TALISMAN_OF_PROTECTION"));
        Assert.Equal(SoulAsceticSc.TFirstGod, sc.IdOf("T_FIRST_GOD"));
        Assert.Equal(SoulAsceticSc.TFifthGod, sc.IdOf("T_FIFTH_GOD"));
        Assert.Equal(SoulAsceticSc.TotemOfTutelary, sc.IdOf("TOTEM_OF_TUTELARY"));
        // every SOA_ skill with a behaviour is registered
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("SOA_", StringComparison.Ordinal) && !s.Name.EndsWith("_MASTERY", StringComparison.Ordinal)))
            Assert.NotNull(SkillImpls.Get(s.Id));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio; Talisman Mastery 10, Soul Mastery 10, SPL 0, level 5.
    [Theory]
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_BLUE_DRAGON, 30500)] // 1250 + 13250 + 750
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_WHITE_TIGER, 14700)] // 600 + 6000 + 750
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_RED_PHOENIX, 26300)] // 1650 + 10750 + 750
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE, 21800)] // 2150 + 8000 + 750
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_FOUR_BEARING_GOD, 4100)] // 50 + 1250 + 750
    [InlineData(SoulAsceticSkills.SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS, 24000)] // 500 + 10000 + 750 + 750
    [InlineData(SoulAsceticSkills.SOA_TALISMAN_OF_SOUL_STEALING, 14900)] // 500 + 6250 + 350 + 350
    public void Ratios(int skillId, int expected)
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(expected, Ratio(skillId, Side(p, 200, p), Side(mob, 99), 5));
    }

    [Fact]
    public void TheFifthGodRaisesTheTalismans()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulAsceticSc.TFifthGod, 100, 5, 10000));
        Assert.Equal(39000, Ratio(SoulAsceticSkills.SOA_TALISMAN_OF_BLUE_DRAGON, Side(p, 200, p), Side(mob, 99), 5)); // + 850 * 5
        Assert.Equal(19500, Ratio(SoulAsceticSkills.SOA_TALISMAN_OF_WHITE_TIGER, Side(p, 200, p), Side(mob, 99), 5)); // + 400 + 2000
        Assert.Equal(32500, Ratio(SoulAsceticSkills.SOA_TALISMAN_OF_RED_PHOENIX, Side(p, 200, p), Side(mob, 99), 5)); // + 600 + 2500
        Assert.Equal(27100, Ratio(SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE, Side(p, 200, p), Side(mob, 99), 5)); // + 150 + 2500
        var s = new StatusData();
        SoulAsceticSkills.Derived(p.Sc, s);
        Assert.Equal(25, s.Smatk); // SC_T_FIFTH_GOD val2 = 5 * val1
    }

    [Fact]
    public void ExorcismMultipliesBySoulsAndUsesThemUp()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var s = env.Data.Skills.Get(SoulAsceticSkills.SOA_EXORCISM_OF_MALICIOUS_SOUL)!;
        // the soul check of castbegin (skill.cpp:9283): no souls, no cast
        Assert.True(TaekwonHooks.ChecksSouls(s.Id));
        Assert.False(TaekwonHooks.UsesSouls(s.Id)); // consumption takes spirit spheres (skill.cpp:9630-9645 default)
        Assert.False(env.Run(() => MonkSkills.CheckCastBegin(p, s, 5)));
        env.Run(() => SoulBalls.Add(env.Map, p, 4));
        Assert.True(env.Run(() => MonkSkills.CheckCastBegin(p, s, 5)));
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(s.Id)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(0, p.SkillState.SoulBall);
        Assert.Equal(4, p.SkillState.SoulBallOld);
        Assert.False(p.Sc.Has(SoulReaperSc.SoulEnergy));
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
        // (150 * 5 + 10 * 2) * 4 souls * 2 = 6160; with SC_SOULCURSE on the target + 100 * 5 before the souls
        Assert.Equal(6160, Ratio(s.Id, Side(p, 200, p), Side(mob, 99), 5));
        var cursed = env.AddPlayer(15, 15, out _, baseLv: 99);
        env.Run(() => StatusChange.Start(env.Map, p, cursed, SoulReaperSc.SoulCurse, 10000, 1, 0, 0, 0, 10000, ScStart.NoAvoid));
        Assert.True(cursed.Sc.Has(SoulReaperSc.SoulCurse));
        Assert.Equal(10160, Ratio(s.Id, Side(p, 200, p), Side(cursed, 99), 5));
    }

    [Fact]
    public void SoulGatheringNeedsSoulCollectAndFillsTheSouls()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var impl = SkillImpls.Get(SoulAsceticSkills.SOA_SOUL_GATHERING)!;
        Assert.False(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, SoulReaperSc.SoulCollect, 100, 1, 0, 600000));
        Assert.True(env.Run(() => impl.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(SoulBalls.Max, p.SkillState.SoulBall); // pc_addsoulball(limit) limit times, capped at MAX_SOUL_BALL
        Assert.True(p.Sc.Has(SoulReaperSc.SoulEnergy));
    }

    [Fact]
    public void TheGodsStepFromFirstToFifth()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        var t = env.Clock.NowMs;
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_BLUE_DRAGON)!.CastEndDamageId(env.Map, p, mob, 1, t, 0));
        Assert.True(p.Sc.Has(SoulAsceticSc.TFirstGod));
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_WHITE_TIGER)!.CastEndNoDamageId(env.Map, p, p, 1, t, 0));
        Assert.True(p.Sc.Has(SoulAsceticSc.TSecondGod));
        Assert.False(p.Sc.Has(SoulAsceticSc.TFirstGod)); // EndOnStart
        // the first god cannot start again during a later one (status.yml Fail)
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_BLUE_DRAGON)!.CastEndDamageId(env.Map, p, mob, 1, t, 0));
        Assert.False(p.Sc.Has(SoulAsceticSc.TFirstGod));
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_RED_PHOENIX)!.CastEndDamageId(env.Map, p, mob, 1, t, 0));
        Assert.True(p.Sc.Has(SoulAsceticSc.TThirdGod));
        Assert.False(p.Sc.Has(SoulAsceticSc.TSecondGod));
        var circle = SkillImpls.Get(SoulAsceticSkills.SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS)!;
        Assert.False(env.Run(() => circle.CheckCastBegin(env.Map, p, 1))); // needs the fourth or fifth god
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE)!.CastEndPos2(env.Map, p, 12, 10, 1, t, 0));
        Assert.True(p.Sc.Has(SoulAsceticSc.TFourthGod));
        Assert.False(p.Sc.Has(SoulAsceticSc.TThirdGod));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE);
        Assert.True(env.Run(() => circle.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => circle.CastEndDamageId(env.Map, p, mob, 3, t, 0));
        Assert.True(p.Sc.Has(SoulAsceticSc.TFifthGod));
        Assert.False(p.Sc.Has(SoulAsceticSc.TFourthGod));
        Assert.Equal(15, p.Sc.Get(SoulAsceticSc.TFifthGod)!.Val2);
    }

    [Fact]
    public void FourBearingGodHitsByTheGodStep()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var impl = SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_FOUR_BEARING_GOD)!;
        int Div()
        {
            var d = new DamageData { Div = 1 };
            impl.ModifyDamageData(d, Side(p, 200, p), Side(p, 99), 5);
            return d.Div;
        }
        Assert.Equal(1, Div());
        foreach (var (sc, div) in new[] { (SoulAsceticSc.TFirstGod, 2), (SoulAsceticSc.TSecondGod, 3), (SoulAsceticSc.TThirdGod, 4),
                     (SoulAsceticSc.TFourthGod, 5), (SoulAsceticSc.TFifthGod, 7) })
        {
            env.Run(() => StatusChange.ScStart1(env.Map, p, p, sc, 100, 1, 10000));
            Assert.Equal(div, Div());
        }
    }

    [Fact]
    public void BlackTortoiseUnitHitsFromTheCaster()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 14, 10);
        var hp = Combat.Hp(mob);
        Assert.True(SoulAsceticSkills.HitsFromCaster(SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE));
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_BLACK_TORTOISE)!.CastEndPos2(env.Map, p, 14, 10, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(SoulAsceticSc.TFourthGod)); // only after the third god
        env.Advance(2000);
        Assert.True(Combat.Hp(mob) < hp || mob.IsDead);
    }

    [Fact]
    public void TalismanOfProtectionHealsEveryThreeSeconds()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        // skill_calc_heal (skill.cpp:572-574): (500 + 10 * 50) * 5 * 200 / 100 + (200 + INT) / 5 * 30 * CRT 0 / 100
        Assert.Equal(10000, SoulAsceticSkills.HealBase(Side(p, 200, p), SoulAsceticSkills.SOA_TALISMAN_OF_PROTECTION, 5));
        Assert.Null(SoulAsceticSkills.HealBase(Side(p, 200, p), SkillIds.AL_HEAL, 5));
        int v2 = 0, v3 = 0, v4 = 0, tt = 0;
        long tick = 30000;
        SoulAsceticSkills.StartValues(env.Map, null, p, SoulAsceticSc.TalismanOfProtection, 5, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal((10, 100), (v4, tt)); // val4 = tick / 3000, the first heal on cast
        var ally = env.AddPlayer(12, 10, out _, baseLv: 99);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, ally, SoulAsceticSkills.SOA_TALISMAN_OF_PROTECTION, 5, env.Clock.NowMs, 0));
        var e = ally.Sc.Get(SoulAsceticSc.TalismanOfProtection);
        Assert.NotNull(e);
        Assert.Equal(p.Id, e.Val2);
        Assert.True(e.Val3 > 0);
        ally.Character.Hp = 1;
        env.Advance(200);
        Assert.True(ally.Character.Hp > 1); // healed on the first tick
    }

    [Fact]
    public void TalismanBuffsNeedAWeaponAndGiveTheirValues()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var ally = env.AddPlayer(12, 10, out var client, baseLv: 99);
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_WARRIOR)!.CastEndNoDamageId(env.Map, p, ally, 5, env.Clock.NowMs, 0));
        Assert.False(ally.Sc.Has(SoulAsceticSc.TalismanOfWarrior)); // bare hands: USESKILL_FAIL_NEED_WEAPON
        int v2 = 0, v3 = 0, v4 = 0, tt = 0;
        long tick = 1000;
        SoulAsceticSkills.StartValues(env.Map, p, ally, SoulAsceticSc.TalismanOfWarrior, 5, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal(10, v2); // 2 * val1
        SoulAsceticSkills.StartValues(env.Map, p, ally, SoulAsceticSc.TalismanOfFiveElements, 5, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal(20, v2); // 4 * val1
        SoulAsceticSkills.StartValues(env.Map, p, ally, SoulAsceticSc.HeavenAndEarth, 10, ref v2, ref v3, ref v4, ref tick, ref tt);
        Assert.Equal(25, v2); // 5 + 2 * val1
        // P.ATK / S.MATK (status.cpp:8568-8569, 8603-8604)
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulAsceticSc.TalismanOfWarrior, 100, 5, 10000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulAsceticSc.TalismanOfMagician, 100, 3, 10000));
        var s = new StatusData();
        SoulAsceticSkills.Derived(p.Sc, s);
        Assert.Equal((10, 6), (s.Patk, s.Smatk));
        // the element and attack rate bonuses (status.cpp:4947-4963)
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulAsceticSc.TalismanOfFiveElements, 100, 5, 10000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulAsceticSc.HeavenAndEarth, 100, 10, 10000));
        var b = new BonusState();
        SoulAsceticSkills.PcBonus(p.Sc, b);
        Assert.Equal((20, 20, 20, 0), (b.MagicAddEle[3], b.RightWeapon.AddEle[0], b.RightWeapon.AddEle[4], b.RightWeapon.AddEle[5]));
        Assert.Equal((25, 25, 25), (b.MagicAtkEle[10], b.ShortAttackAtkRate, b.LongAttackAtkRate));
        // SOA_SOUL_MASTERY SPL (status.cpp:4333-4334)
        var bs = new StatusData();
        SoulAsceticSkills.BaseStats(p, bs);
        Assert.Equal(10, bs.Spl);
    }

    [Fact]
    public void SoulStealingGivesSp()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        p.Character.Sp = 100;
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_TALISMAN_OF_SOUL_STEALING)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal(100 + (100 + 200 / 50) * 5, p.Character.Sp); // 520 SP
    }

    [Fact]
    public void SoulOfHeavenAndEarthRefillsSp()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        p.Character.Sp = 10;
        env.Run(() => SkillImpls.Get(SoulAsceticSkills.SOA_SOUL_OF_HEAVEN_AND_EARTH)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        Assert.Equal(p.Status.MaxSp, p.Character.Sp);
        Assert.Equal(25, p.Sc.Get(SoulAsceticSc.HeavenAndEarth)!.Val2);
    }

    [Fact]
    public void TotemHealsAndReplacesTheOldOne()
    {
        var env = new SkillEnv();
        var p = Ascetic(env, 10, 10);
        var impl = SkillImpls.Get(SoulAsceticSkills.SOA_TOTEM_OF_TUTELARY)!;
        env.Run(() => impl.CastEndPos2(env.Map, p, 10, 10, 1, env.Clock.NowMs, 0));
        env.Run(() => impl.CastEndPos2(env.Map, p, 11, 10, 1, env.Clock.NowMs, 0));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SoulAsceticSkills.SOA_TOTEM_OF_TUTELARY); // skill_clear_group(src, 1)
        p.Character.Hp = 1;
        env.Advance(2500);
        Assert.True(p.Sc.Has(SoulAsceticSc.TotemOfTutelary));
        Assert.True(p.Character.Hp > 1); // (500 + 500 + 500 + 0) * (200 / 100)
        // Exorcism gains under the totem (exorcismofmalicioussoul.cpp)
        p.SkillState.SoulBallOld = 1;
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal((150 + 20 + 100) * 2, Ratio(SoulAsceticSkills.SOA_EXORCISM_OF_MALICIOUS_SOUL, Side(p, 200, p), Side(mob, 99), 1));
    }
}
