using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Warlock skills (Skills/WarlockSkills.cs).</summary>
public sealed class WarlockSkillTests
{
    private const short JobWarlock = 4055;

    private static BattleUnit Side(Unit u, int level, int intStat = 0) => new(u, BlType.Pc, new StatusData { Int = intStat }, level, 0, 0, 1, 1);

    private static Player Warlock(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobWarlock, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("MG_") || s.Name.StartsWith("WZ_") || s.Name.StartsWith("WL_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    [Theory]
    [InlineData(WarlockSkills.WL_SOULEXPANSION, 5, 100, 0, 2100)]       // 1000 + 200 * 5 + INT 100
    [InlineData(WarlockSkills.WL_JACKFROST, 5, 100, 0, 2500)]           // 1000 + 300 * 5
    [InlineData(WarlockSkills.WL_CRIMSONROCK, 5, 100, 0, 3700)]         // 700 + 600 * 5
    [InlineData(WarlockSkills.WL_FROSTMISTY, 5, 100, 0, 700)]           // 200 + 100 * 5
    [InlineData(WarlockSkills.WL_HELLINFERNO, 5, 100, 0, 2000)]         // 400 * 5
    [InlineData(WarlockSkills.WL_HELLINFERNO, 5, 100, 2, 3000)]         // + 200 * 5 for the dark hit
    [InlineData(WarlockSkills.WL_DRAINLIFE, 5, 100, 0, 1100)]           // 200 * 5 + INT 100
    [InlineData(WarlockSkills.WL_CHAINLIGHTNING_ATK, 5, 100, 0, 1000)]  // 100 + 400 + 100 * 5
    [InlineData(WarlockSkills.WL_CHAINLIGHTNING_ATK, 5, 100, 8, 1800)]  // + 100 * mflag
    [InlineData(WarlockSkills.WL_TETRAVORTEX_FIRE, 10, 99, 0, 4800)]    // 800 + 400 * 10
    [InlineData(WarlockSkills.WL_SUMMON_ATK_WATER, 2, 100, 0, 300)]     // 100 + 200
    public void Ratios(int skillId, int lv, int baseLv, int mflag, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobWarlock, baseLv: baseLv);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, baseLv, 100), Side(p, baseLv), lv, ref ratio, mflag);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void HellInfernoSecondHitIsDark()
    {
        Assert.Equal(7, WarlockSkills.Element(WarlockSkills.WL_HELLINFERNO, 2, 3));
        Assert.Equal(3, WarlockSkills.Element(WarlockSkills.WL_HELLINFERNO, 0, 3));
    }

    [Fact]
    public void SummonsFillFreeSpheresAndLevelTwoTurnsThemAll()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var fb = SkillImpls.Get(WarlockSkills.WL_SUMMONFB)!;
        for (var i = 0; i < 6; i++) env.Run(() => fb.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        for (var i = WarlockSc.Sphere1; i <= WarlockSc.Sphere5; i++) Assert.Equal(WarlockSkills.WlsFire, p.Sc.Get(i)!.Val1);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_SUMMONSTONE)!.CastEndNoDamageId(env.Map, p, p, 2, env.Clock.NowMs, 0));
        for (var i = WarlockSc.Sphere1; i <= WarlockSc.Sphere5; i++) Assert.Equal(WarlockSkills.WlsStone, p.Sc.Get(i)!.Val1);
        var sp = p.Character.Sp;
        env.Advance(1100);
        Assert.True(p.Character.Sp < sp); // each sphere costs 1 SP a second
    }

    [Fact]
    public void TetraVortexUsesFourSpheres()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        foreach (var (skill, lv) in new[] { (WarlockSkills.WL_SUMMONFB, 1), (WarlockSkills.WL_SUMMONBL, 1), (WarlockSkills.WL_SUMMONWB, 1),
                     (WarlockSkills.WL_SUMMONSTONE, 1), (WarlockSkills.WL_SUMMONFB, 1) })
            env.Run(() => SkillImpls.Get(skill)!.CastEndNoDamageId(env.Map, p, p, lv, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(WarlockSc.Sphere5));
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_TETRAVORTEX)!.CastEndDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        for (var i = WarlockSc.Sphere1; i <= WarlockSc.Sphere5; i++) Assert.False(p.Sc.Has(i));
        Assert.Equal(3, SkillTimers.Of(p).Count); // 5 spheres: the first goes, 4 hits (the first one at once)
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void ReleaseFiresTheSpheres()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_SUMMONWB)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_SUMMONBL)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_RELEASE)!.CastEndDamageId(env.Map, p, mob, 2, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(WarlockSc.Sphere1));
        // sphere 1 (water) fires at once, sphere 2 (wind) one attack delay later
        Assert.Equal(new[] { WarlockSkills.WL_SUMMON_ATK_WIND }, SkillTimers.Of(p).Select(e => e.SkillId).ToArray());
    }

    [Fact]
    public void ChainLightningBouncesAtLeastFourTimes()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORC_LORD", 12, 10);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_CHAINLIGHTNING)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        var hits = 0;
        for (var i = 0; i < 60 && !mob.IsDead; i++)
        {
            var before = Combat.Hp(mob);
            env.Advance(100);
            if (Combat.Hp(mob) < before) hits++;
        }
        Assert.True(mob.IsDead || hits >= 4, $"hits {hits}");
        Assert.Empty(SkillTimers.Of(p)); // alone: no new target after 4 hits
    }

    [Fact]
    public void MarshOfAbyssLowersAgiDexAndSpeed()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var t = env.AddPlayer(12, 10, out _, job: JobWarlock, baseLv: 1);
        env.Run(() => StatusChange.Start(env.Map, p, t, WarlockSc.MarshOfAbyss, 10000, 5, 30000, ScStart.NoAvoid));
        var e = t.Sc.Get(WarlockSc.MarshOfAbyss)!;
        Assert.Equal(15, e.Val2); // 3 % a level on players
        Assert.Equal(50, e.Val3);
        Assert.Equal(15, WarlockSkills.MarshRate(t.Sc));
    }

    [Fact]
    public void WhiteImprisonOnSelfAlwaysWorksAndHurtsWhenItEnds()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_WHITEIMPRISON)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(WarlockSc.WhiteImprison));
        var hp = p.Character.Hp;
        env.Advance(5100);
        Assert.False(p.Sc.Has(WarlockSc.WhiteImprison));
        Assert.Equal(hp - 2000, p.Character.Hp); // 400 * lv
    }

    [Fact]
    public void SpheresAreForPlayersOnly()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 12, 10);
        Assert.False(env.Run(() => StatusChange.ScStart2(env.Map, mob, mob, WarlockSc.Sphere1, 100, WarlockSkills.WlsFire, 1, 60000)));
    }
    [Fact]
    public void RecognizedSpellRaisesMinMatk()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.RecognizedSpell, 100, 1, 60_000));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.Equal(p.Status.MatkMax, p.Status.MatkMin); // status.cpp:6321-6323
    }

    [Fact]
    public void WhiteImprisonBlocksAllButGhostAndSoulSkills()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => StatusChange.ScStart2(env.Map, p, mob, WarlockSc.WhiteImprison, 10000, 5, p.Id, 60_000));
        Assert.True(mob.Sc.Has(WarlockSc.WhiteImprison));
        long dmg = 100;
        Assert.True(env.Run(() => WarlockSkills.WhiteImprisonBlock(p, mob, SkillIds.MG_FIREBOLT, 10, ref dmg)));
        Assert.True(mob.Sc.Has(WarlockSc.WhiteImprison));
        Assert.False(env.Run(() => WarlockSkills.WhiteImprisonBlock(p, mob, WarlockSkills.WL_SOULEXPANSION, 5, ref dmg)));
        Assert.Equal(200, dmg); // double damage, the imprisonment ends (battle.cpp:1495-1498)
        Assert.False(mob.Sc.Has(WarlockSc.WhiteImprison));
    }

    // ---- 2026-12-15 third-job leftovers ----

    [Fact]
    public void RecognizedSpellAndTelekinesisIntenseChangeTheSpCost()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var soul = env.Data.Skills.Get(SkillIds.MG_SOULSTRIKE)!; // ghost
        var bolt = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        int soulSp = UnitSkill.Requirement(p, soul, 10).Sp, boltSp = UnitSkill.Requirement(p, bolt, 10).Sp;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.RecognizedSpell, 100, 1, 60_000));
        Assert.Equal(boltSp + boltSp / 4, UnitSkill.Requirement(p, bolt, 10).Sp); // skill.cpp:9805-9806
        env.Run(() => StatusChange.End(env.Map, p, WarlockSc.RecognizedSpell));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.TelekinesisIntense, 100, 5, 60_000)); // val2 = 50
        Assert.Equal(soulSp - soulSp * 50 / 100, UnitSkill.Requirement(p, soul, 10).Sp); // ghost only (skill.cpp:9809-9810)
        Assert.Equal(boltSp, UnitSkill.Requirement(p, bolt, 10).Sp);
    }

    [Fact]
    public void TelekinesisIntenseCutsTheVariableCastTime()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        var bolt = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        var before = UnitSkill.VfCastFix(env.Data, p, bolt, 10, 10_000);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.TelekinesisIntense, 100, 5, 60_000));
        Assert.True(UnitSkill.VfCastFix(env.Data, p, bolt, 10, 10_000) < before); // VARCAST_REDUCTION(val2) (skill.cpp:10338-10339)
    }

    [Fact]
    public void TelekinesisIntenseRaisesGhostDamageAfterTheElementTable()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.TelekinesisIntense, 100, 5, 60_000)); // val3 = 200
        var rnd = new MapBattleRandom(env.Map.Random);
        var table = env.Data.AttrFix.Get(1, 8, 0); // ghost on neutral 1
        long expected = 1000 - 1000 * (100 - table) / 100;
        expected -= expected * (100 - 300) / 100; // ratio restarts at 100 + 100 * 200 / 100 (battle.cpp:554-563)
        Assert.Equal(expected, WeaponAttack.AttrFix(env.Data, rnd, 1000, 8, 0, 1, 0, p.Sc));
        Assert.Equal(WeaponAttack.AttrFix(env.Data, rnd, 1000, 3, 0, 1), WeaponAttack.AttrFix(env.Data, rnd, 1000, 3, 0, 1, 0, p.Sc)); // fire: no change
    }

    [Fact]
    public void RecognizedSpellHealsWithTheMaximumMatk()
    {
        var env = new SkillEnv();
        var p = Warlock(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, WarlockSc.RecognizedSpell, 100, 1, 60_000));
        var st = new StatusData { Int = 50, Dex = 1, Luk = 1 };
        st.Rhw.Matk = 100;
        st.Rhw.WeaponLevel = 4;
        var src = new BattleUnit(p, BlType.Pc, st, 50, 0, 0, 1, 1);
        var heals = Enumerable.Range(1, 8).Select(seed =>
            MagicAttack.Heal(src, src, env.Data, new MapBattleRandom(new SeededRandom(seed)), SkillIds.AL_HEAL, 10, heal: true)).Distinct().ToList();
        Assert.Single(heals); // min = max: no random part (skill.cpp:718-719)
    }

    [Fact]
    public void MonsterTetraVortexAboveLevelFiveSplashesEveryElement()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var a = env.AddPlayer(12, 10, out _, baseLv: 99);
        var b = env.AddPlayer(13, 10, out _, baseLv: 99);
        env.Run(() => SkillImpls.Get(WarlockSkills.WL_TETRAVORTEX)!.CastEndDamageId(env.Map, mob, a, 6, env.Clock.NowMs, 0));
        var timers = SkillTimers.Of(mob);
        Assert.Equal(6, timers.Count); // 4 elements x 2 targets in the splash, the first element at once (tetravortex.cpp:25-28, 84-86)
        Assert.Equal(3, timers.Count(t => t.TargetId == b.Id));
        Assert.All(timers, t => Assert.Equal(0, t.Type)); // type 0: no final status
    }
}
