using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Arch Mage skills (Skills/ArchMageSkills.cs). Expected values follow rathena src/map/skills/mage/*.cpp, skill.cpp
/// and status.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class ArchMageSkillTests
{
    private const short JobArchMage = 4255;

    private static Player ArchMage(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobArchMage, baseLv: 200, intStat: 120, dex: 120);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['A', 'G', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.Sp = 1000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int spl = 0, int race = 0) =>
        new(u, BlType.Pc, new StatusData { Spl = spl }, level, race, 0, 1, 1);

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
                     (ArchMageSkills.AG_DEADLY_PROJECTION, "AG_DEADLY_PROJECTION"), (ArchMageSkills.AG_ASTRAL_STRIKE, "AG_ASTRAL_STRIKE"),
                     (ArchMageSkills.AG_CRIMSON_ARROW_ATK, "AG_CRIMSON_ARROW_ATK"), (ArchMageSkills.AG_FROZEN_SLASH, "AG_FROZEN_SLASH"),
                     (ArchMageSkills.AG_DESTRUCTIVE_HURRICANE_CLIMAX, "AG_DESTRUCTIVE_HURRICANE_CLIMAX"),
                     (ArchMageSkills.AG_ENERGY_CONVERSION, "AG_ENERGY_CONVERSION"), (ArchMageSkills.AG_CLIMAX, "AG_CLIMAX"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(ArchMageSc.DeadlyDefeasance, sc.IdOf("DEADLY_DEFEASANCE"));
        Assert.Equal(ArchMageSc.ClimaxDesHu, sc.IdOf("CLIMAX_DES_HU"));
        Assert.Equal(ArchMageSc.Climax, sc.IdOf("CLIMAX"));
        Assert.Equal(ArchMageSc.ClimaxCryImp, sc.IdOf("CLIMAX_CRYIMP"));
        Assert.Equal(ArchMageSc.ClimaxDesHu, env.Data.Skills.Get(ArchMageSkills.AG_DESTRUCTIVE_HURRICANE)!.Sc);
    }

    [Theory]
    [InlineData(ArchMageSkills.AG_DEADLY_PROJECTION, 5, 99, 0, 14000)]       // 2800 * 5
    [InlineData(ArchMageSkills.AG_ASTRAL_STRIKE, 10, 99, 0, 26700)]          // 700 + 26000
    [InlineData(ArchMageSkills.AG_ASTRAL_STRIKE_ATK, 10, 200, 100, 15000)]   // (6500 + 1000) * 2
    [InlineData(ArchMageSkills.AG_CRIMSON_ARROW, 5, 99, 100, 2300)]          // 2000 + 300
    [InlineData(ArchMageSkills.AG_CRIMSON_ARROW_ATK, 5, 99, 0, 3750)]
    [InlineData(ArchMageSkills.AG_STORM_CANNON, 5, 99, 0, 7750)]
    [InlineData(ArchMageSkills.AG_CRYSTAL_IMPACT, 5, 99, 0, 7400)]           // 400 + 7000
    [InlineData(ArchMageSkills.AG_DESTRUCTIVE_HURRICANE, 5, 99, 0, 16850)]   // 600 + 16250
    [InlineData(ArchMageSkills.AG_DESTRUCTIVE_HURRICANE_CLIMAX, 5, 200, 0, 12500)] // no RE_LVL_DMOD (destructivehurricane.cpp:75-77)
    [InlineData(ArchMageSkills.AG_FROZEN_SLASH, 5, 99, 0, 5200)]             // 450 + 4750
    [InlineData(ArchMageSkills.AG_ROCK_DOWN, 5, 99, 0, 7750)]
    [InlineData(ArchMageSkills.AG_SOUL_VC_STRIKE, 5, 99, 0, 1700)]           // 50 + 1650
    [InlineData(ArchMageSkills.AG_RAIN_OF_CRYSTAL, 5, 99, 0, 3980)]          // 180 + 3800
    [InlineData(ArchMageSkills.AG_MYSTERY_ILLUSION, 5, 99, 0, 4750)]
    [InlineData(ArchMageSkills.AG_STRANTUM_TREMOR, 5, 99, 0, 3750)]          // 100 + 3650
    [InlineData(ArchMageSkills.AG_TORNADO_STORM, 5, 99, 0, 3900)]
    [InlineData(ArchMageSkills.AG_FLORAL_FLARE_ROAD, 5, 99, 0, 3750)]        // 50 + 3700
    [InlineData(ArchMageSkills.AG_ALL_BLOOM_ATK2, 5, 200, 0, 85000)]         // no RE_LVL_DMOD
    public void Ratios(int skillId, int lv, int level, int spl, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, level, spl), Side(mob, 99), lv));
    }

    [Fact]
    public void ClimaxAndRaceRaiseTheRatios()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        // Astral Strike 10 against undead: + 1500
        Assert.Equal(26700 + 1500, Ratio(ArchMageSkills.AG_ASTRAL_STRIKE, Side(p, 99), Side(p, 99, race: 1), 10));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.Climax, 100, 3, 300000));
        Assert.Equal(5200 + 150 + 1750, Ratio(ArchMageSkills.AG_FROZEN_SLASH, Side(p, 99), Side(p, 99), 5));
        Assert.Equal(7750 + 1500, Ratio(ArchMageSkills.AG_ROCK_DOWN, Side(p, 99), Side(p, 99), 5));
        Assert.Equal(7750 + 1500, Ratio(ArchMageSkills.AG_STORM_CANNON, Side(p, 99), Side(p, 99), 5));
        // Crimson Arrow's splash hits twice under Climax
        var d = new DamageData { Div = 1 };
        SkillImpls.Get(ArchMageSkills.AG_CRIMSON_ARROW_ATK)!.ModifyDamageData(d, Combat.Side(p), Side(p, 99), 5);
        Assert.Equal(2, d.Div);
    }

    [Fact]
    public void DeadlyProjectionMarksAndHitsTheTarget()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, ArchMageSkills.AG_DEADLY_PROJECTION, 1, env.Clock.NowMs, 0));
        env.Advance(1000); // the damage lands after the delay
        Assert.True(mob.IsDead || mob.Sc.Has(ArchMageSc.DeadlyDefeasance));
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void CrimsonArrowHitsTheLineAndSplashes()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 14, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, ArchMageSkills.AG_CRIMSON_ARROW, 1, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == ArchMageSkills.AG_CRIMSON_ARROW_ATK);
    }

    [Fact]
    public void CrimsonArrowIsShownAsASplashWithItsLevel()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, mob, ArchMageSkills.AG_CRIMSON_ARROW, 3, env.Clock.NowMs, SkillFlag.Level));
        // skill.cpp:3112-3115: AG_CRIMSON_ARROW keeps its level and is shown as DMG_SPLASH
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == ArchMageSkills.AG_CRIMSON_ARROW && n.Level == 3 && n.Action == (sbyte)DamageType.Splash);
    }

    [Fact]
    public void GroundUnitsHitWhoStandsInThem()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ArchMageSkills.AG_TORNADO_STORM, 1, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_TORNADO_STORM);
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void AstralStrikeHitsTheAreaAndLeavesItsUnit()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 11);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ArchMageSkills.AG_ASTRAL_STRIKE, 1, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_ASTRAL_STRIKE);
    }

    [Fact]
    public void EnergyConversionGivesSpBackUnlessFull()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out var client);
        p.Character.MaxSp = 2000;
        p.Character.Sp = 100;
        env.Run(() => SkillImpls.Get(ArchMageSkills.AG_ENERGY_CONVERSION)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(100 + 15 * 80, p.Character.Sp); // 5 * 6 / 2 * 80
        p.Character.Sp = 2000;
        client.Clear();
        env.Run(() => SkillImpls.Get(ArchMageSkills.AG_ENERGY_CONVERSION)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == ArchMageSkills.AG_ENERGY_CONVERSION);
    }

    [Fact]
    public void ClimaxStatusesAddTheirBonuses()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var def = p.Status.Def;
        var mdef = p.Status.Mdef;
        env.Run(() =>
        {
            StatusChange.ScStart1(env.Map, p, p, ArchMageSc.ClimaxCryImp, 100, 5, 300000);
            StatusNotify.Recalc(p, env.Data);
        });
        Assert.Equal(def + 300, p.Status.Def);
        Assert.Equal(mdef + 100, p.Status.Mdef);
        var b = new BonusState();
        ArchMageSkills.PcBonus(p.Sc, b);
        Assert.Equal(30, b.SubEle[1]);
        Assert.Equal(30, b.MagicAtkEle[1]);
        Assert.Equal(0, ArchMageSkills.Matk(p.Sc));
    }

    // ---- Violent Quake / All Bloom, pc_skillatk_bonus, Deadly Defeasance, Crystal Impact under Climax 5 ----

    [Fact]
    public void ViolentQuakeDropsRocksOneIntervalApart()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out var client);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ArchMageSkills.AG_VIOLENT_QUAKE, 1, env.Clock.NowMs, 0));
        // Duration1 1200 / Unit Interval 300 = 4 rocks, each with its delay as the limit (skill.cpp:6139-6143)
        var rocks = SkillUnits.Groups(env.Map).Where(g => g.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE_ATK).ToList();
        Assert.Equal(4, rocks.Count);
        Assert.Equal([300L, 600L, 900L, 1200L], rocks.Select(g => g.Limit).Order());
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE);
        env.Advance(1500);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE_ATK);
        // each rock showed its fall with level -1 (no skill name)
        Assert.Contains(client.Of<ZcNotifyGroundskill>(), n => n.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE_ATK && n.Level == -1);
    }

    [Fact]
    public void RisingRocksHitWhoStandsUnderThem()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        // one rock straight on the monster, falling after 300 ms
        env.Run(() => SkillUnits.Place(env.Map, p, ArchMageSkills.AG_VIOLENT_QUAKE_ATK, 1, 15, 10, env.Clock.NowMs, 300));
        env.Advance(100);
        Assert.Equal(hp, Combat.Hp(mob)); // no damage until it falls
        env.Advance(600);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void AllBloomUnderClimaxFiveEndsWithTheBigHit()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.Climax, 100, 5, 300000));
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ArchMageSkills.AG_ALL_BLOOM, 1, env.Clock.NowMs, 0));
        var atk2 = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_ALL_BLOOM_ATK2);
        Assert.Equal(1500, atk2.Limit); // after the 4 buds: i = 5 when the loop ends
    }

    [Fact]
    public void ClimaxFourGivesTheStatusInsteadOfRocks()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.Climax, 100, 4, 300000));
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ArchMageSkills.AG_VIOLENT_QUAKE, 1, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE_ATK);
        Assert.True(mob.Sc.Has(ArchMageSc.ClimaxEarth));
        Assert.Equal(3000, Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == ArchMageSkills.AG_VIOLENT_QUAKE).Limit);
        // SC_CLIMAX_EARTH: earth damage +100% in battle_calc_cardfix_debuff
        Assert.Equal(200, SorcererSkills.CardfixDebuff(mob.Sc, 2, 100));
        Assert.Equal(100, SorcererSkills.CardfixDebuff(mob.Sc, 3, 100));
    }

    [Theory]
    [InlineData(ArchMageSkills.AG_DESTRUCTIVE_HURRICANE, 3, 150)]
    [InlineData(ArchMageSkills.AG_DESTRUCTIVE_HURRICANE, 5, -20)]
    [InlineData(ArchMageSkills.AG_VIOLENT_QUAKE_ATK, 1, -50)]
    [InlineData(ArchMageSkills.AG_VIOLENT_QUAKE_ATK, 3, 200)]
    [InlineData(ArchMageSkills.AG_ALL_BLOOM_ATK, 3, 300)]
    [InlineData(ArchMageSkills.AG_CRYSTAL_IMPACT, 3, 50)]
    [InlineData(ArchMageSkills.AG_CRYSTAL_IMPACT, 4, -50)]
    [InlineData(ArchMageSkills.AG_CRYSTAL_IMPACT_ATK, 4, 150)]
    [InlineData(ArchMageSkills.AG_CRYSTAL_IMPACT_ATK, 3, 0)]
    public void ClimaxAddsToTheSkillAtkRatio(int skillId, int climax, int expected)
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        Assert.Equal(0, ThirdJobExtras.MagicSkillAtkRate(p, skillId));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.Climax, 100, climax, 300000));
        Assert.Equal(expected, ThirdJobExtras.MagicSkillAtkRate(p, skillId));
        // a bSkillAtk item bonus adds to it (pc_skillatk_bonus); the _ATK hits count as their parent (skill_dummy2skill_id, pc.cpp:9577)
        p.Status.Bonus.SkillAtk.Add(new ItemBonus { Id = SkillDummy.ToSkillId(env.Data.Skills, skillId), Val = 10 });
        Assert.Equal(expected + 10, ThirdJobExtras.MagicSkillAtkRate(p, skillId));
    }

    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    [Fact]
    public void SkillAtkBonusRaisesMagicDamage()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        var src = Combat.Side(p);
        var t = Combat.Side(mob);
        long Dmg() => MagicAttack.Calc(src, t, env.Data, new ZeroRandom(), ArchMageSkills.AG_SOUL_VC_STRIKE, 1, 0).Damage1;
        var before = Dmg();
        p.Status.Bonus.SkillAtk.Add(new ItemBonus { Id = ArchMageSkills.AG_SOUL_VC_STRIKE, Val = 50 });
        var after = Dmg();
        Assert.InRange(after, before * 3 / 2 - 2, before * 3 / 2 + 2);
    }

    [Fact]
    public void DeadlyDefeasanceClearsNoMagicDamage()
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.DeadlyDefeasance, 100, 1, 300000));
        var b = new BonusState { NoMagicDamage = 80 };
        ArchMageSkills.PcBonus(p.Sc, b);
        Assert.Equal(0, b.NoMagicDamage);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, true)]
    public void CrystalImpactAftershockSplashesFiveByFiveUnderClimaxFive(int climax, bool hit)
    {
        var env = new SkillEnv();
        var p = ArchMage(env, 10, 10, out _);
        var center = env.AddMob("ORK_WARRIOR", 15, 10);
        var near = env.AddMob("ORK_WARRIOR", 17, 10); // 2 cells from the target
        var hp = Combat.Hp(near);
        if (climax > 0) env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchMageSc.Climax, 100, climax, 300000));
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, center, ArchMageSkills.AG_CRYSTAL_IMPACT_ATK, 1, env.Clock.NowMs, SkillFlag.Level));
        env.Advance(500);
        Assert.Equal(hit, near.IsDead || Combat.Hp(near) < hp); // the database splash does not reach it; Climax 5 does
    }
}
