using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Biolo skills (Skills/BioloSkills.cs). Expected values follow rathena src/map/skills/merchant/*.cpp, skill.cpp and
/// status.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class BioloSkillTests
{
    private const short JobBiolo = 4259;
    private const int RcFormless = 0, RcBrute = 2, RcPlant = 3;

    private static Player Biolo(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobBiolo, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['B', 'O', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int race = RcBrute) =>
        new(u, BlType.Pc, new StatusData { Pow = pow }, level, race, 0, 1, 1);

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
                     (BioloSkills.BO_ACIDIFIED_ZONE_WATER_ATK, "BO_ACIDIFIED_ZONE_WATER_ATK"), (BioloSkills.BO_ACIDIFIED_ZONE_FIRE_ATK, "BO_ACIDIFIED_ZONE_FIRE_ATK"),
                     (BioloSkills.BO_BIONIC_PHARMACY, "BO_BIONIC_PHARMACY"), (BioloSkills.BO_BIONICS_M, "BO_BIONICS_M"),
                     (BioloSkills.BO_THE_WHOLE_PROTECTION, "BO_THE_WHOLE_PROTECTION"), (BioloSkills.BO_ADVANCE_PROTECTION, "BO_ADVANCE_PROTECTION"),
                     (BioloSkills.BO_ACIDIFIED_ZONE_WATER, "BO_ACIDIFIED_ZONE_WATER"), (BioloSkills.BO_ACIDIFIED_ZONE_FIRE, "BO_ACIDIFIED_ZONE_FIRE"),
                     (BioloSkills.BO_WOODENWARRIOR, "BO_WOODENWARRIOR"), (BioloSkills.BO_WOODEN_FAIRY, "BO_WOODEN_FAIRY"),
                     (BioloSkills.BO_CREEPER, "BO_CREEPER"), (BioloSkills.BO_RESEARCHREPORT, "BO_RESEARCHREPORT"),
                     (BioloSkills.BO_HELLTREE, "BO_HELLTREE"), (BioloSkills.BO_EXPLOSIVE_POWDER, "BO_EXPLOSIVE_POWDER"),
                     (BioloSkills.BO_MAYHEMIC_THORNS, "BO_MAYHEMIC_THORNS"), (BioloSkills.BO_MYSTERY_POWDER, "BO_MYSTERY_POWDER"),
                     (BioloSkills.BO_DUST_EXPLOSION, "BO_DUST_EXPLOSION"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(BioloSc.ResearchReport, sc.IdOf("RESEARCHREPORT"));
        Assert.Equal(BioloSc.MysteryPowder, sc.IdOf("MYSTERY_POWDER"));
        Assert.Equal(BioloSc.BionicHelltree, sc.IdOf("BIONIC_HELLTREE"));
        Assert.Equal(BioloSc.ProtectShadowEquip, sc.IdOf("PROTECTSHADOWEQUIP"));
        Assert.Equal("SUMMON_WOODENWARRIOR", env.Data.Mobs.Get(BioloSkills.MobIdWoodenWarrior)!.AegisName);
        Assert.Equal("SUMMON_HELLTREE", env.Data.Mobs.Get(BioloSkills.MobIdHellTree)!.AegisName);
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio.
    [Theory]
    [InlineData(BioloSkills.BO_ACIDIFIED_ZONE_WATER, 5, 10, 4100)] // 2000 + 50
    [InlineData(BioloSkills.BO_ACIDIFIED_ZONE_FIRE_ATK, 5, 10, 4100)] // the _ATK hit shares it
    [InlineData(BioloSkills.BO_DUST_EXPLOSION, 5, 0, 7200)] // 500 + 3100
    [InlineData(BioloSkills.BO_EXPLOSIVE_POWDER, 5, 0, 7500)] // 500 + 3250
    [InlineData(BioloSkills.BO_MAYHEMIC_THORNS, 10, 0, 7200)] // 200 + 3400
    [InlineData(BioloSkills.BO_MYSTERY_POWDER, 5, 0, 43000)] // 1500 + 20000
    public void Ratios(int skillId, int lv, int pow, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, 200, pow), Side(mob, 99), lv));
    }

    [Fact]
    public void ResearchReportRaisesTheDamageSkills()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, BioloSkills.BO_RESEARCHREPORT, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(BioloSc.ResearchReport));
        var src = Side(p, 200, 10);
        // 2050 + 50% = 3075 (x2 = 6150); formless or plant: + 50% again = 4612 (x2 = 9224)
        Assert.Equal(6150, Ratio(BioloSkills.BO_ACIDIFIED_ZONE_GROUND, src, Side(mob, 99, race: RcBrute), 5));
        Assert.Equal(9224, Ratio(BioloSkills.BO_ACIDIFIED_ZONE_GROUND, src, Side(mob, 99, race: RcPlant), 5));
        Assert.Equal(9224, Ratio(BioloSkills.BO_ACIDIFIED_ZONE_WIND_ATK, src, Side(mob, 99, race: RcFormless), 5));
        var plain = Side(p, 200);
        Assert.Equal(9400, Ratio(BioloSkills.BO_DUST_EXPLOSION, plain, Side(mob, 99), 5)); // + 50 + 1050
        Assert.Equal(8500, Ratio(BioloSkills.BO_EXPLOSIVE_POWDER, plain, Side(mob, 99), 5)); // + 500
        Assert.Equal(7600, Ratio(BioloSkills.BO_MAYHEMIC_THORNS, plain, Side(mob, 99), 10)); // + 200
        var d = new DamageData { Div = 3 };
        SkillImpls.Get(BioloSkills.BO_EXPLOSIVE_POWDER)!.ModifyDamageData(d, plain, Side(mob, 99), 5);
        Assert.Equal(5, d.Div);
        SkillImpls.Get(BioloSkills.BO_MAYHEMIC_THORNS)!.ModifyDamageData(d, plain, Side(mob, 99), 5);
        Assert.Equal(4, d.Div);
        // one item less for the zones (skill.cpp:10057-10062)
        var items = new List<(int Item, int Amount)> { (6360, 2) };
        BioloSkills.AdjustItems(p, BioloSkills.BO_ACIDIFIED_ZONE_FIRE, items);
        Assert.Equal(1, items[0].Amount);
        BioloSkills.AdjustItems(p, BioloSkills.BO_DUST_EXPLOSION, items);
        Assert.Equal(1, items[0].Amount);
    }

    [Fact]
    public void AcidifiedZoneHitOnAPlayerLeavesAZoneUnderIt()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        var other = env.AddPlayer(13, 10, out _, baseLv: 99);
        var mob = env.AddMob("PORING", 20, 20);
        env.Run(() => SkillImpls.Get(BioloSkills.BO_ACIDIFIED_ZONE_WATER)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == BioloSkills.BO_ACIDIFIED_ZONE_WATER);
        env.Run(() => SkillImpls.Get(BioloSkills.BO_ACIDIFIED_ZONE_WATER)!.CastEndDamageId(env.Map, p, other, 5, env.Clock.NowMs, 0));
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == BioloSkills.BO_ACIDIFIED_ZONE_WATER);
        Assert.Contains(g.Units, u => u.X == 13 && u.Y == 10);
        Assert.Equal(BioloSkills.BO_ACIDIFIED_ZONE_WATER_ATK, BioloSkills.ZoneAttack(BioloSkills.BO_ACIDIFIED_ZONE_WATER));
        Assert.True(BioloSkills.LongRange(BioloSkills.BO_ACIDIFIED_ZONE_GROUND_ATK));
        Assert.False(BioloSkills.LongRange(BioloSkills.BO_ACIDIFIED_ZONE_GROUND));
    }

    [Fact]
    public void ZoneUnitHitsAMonsterStandingInIt()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillUnits.Place(env.Map, p, BioloSkills.BO_ACIDIFIED_ZONE_FIRE, 5, 15, 10, env.Clock.NowMs));
        env.Advance(1000);
        Assert.True(Combat.Hp(mob) < hp);
    }

    [Fact]
    public void BionicTakesItsMastersStatsAndHasALimit()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, BioloSkills.BO_HELLTREE, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(BioloSc.BionicHelltree));
        var tree = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        Assert.Equal(MobAiType.Bionic, tree.SpecialAi);
        var m = SkillTree.Check(p, BioloSkills.BO_BIONICS_M);
        Assert.Equal((5000 + 40000 * m) * p.Status.Vit / 100 + 20000, tree.Status.MaxHp);
        Assert.Equal(2 * p.Status.Batk + 600 * m + 2000, tree.Status.Rhw.Atk2);
        Assert.Equal(p.Status.Def + 20 * m, tree.Status.Def);
        // battle_get_exception_ai: a normal monster may attack a bionic
        var mob = env.AddMob("PORING", 14, 10);
        Assert.True(env.Run(() => MobSummons.EnemyRule(mob, tree)));
        if (env.Data.Skills.Get(BioloSkills.BO_HELLTREE)!.GetMaxCount(1) > 0)
            Assert.False(env.Run(() => SkillImpls.Get(BioloSkills.BO_HELLTREE)!.CheckCastEnd(env.Map, p, 1))); // skill.cpp:9464-9477
        Assert.True(env.Run(() => SkillImpls.Get(BioloSkills.BO_HELLTREE)!.CheckCastBegin(env.Map, p, 1)));
        Assert.True(env.Run(() => SkillImpls.Get(BioloSkills.BO_CREEPER)!.CheckCastEnd(env.Map, p, 1)));
    }

    [Fact]
    public void BionicPharmacyAlwaysMakesTenPlusLevel()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        env.Run(() => SkillImpls.Get(BioloSkills.BO_BIONIC_PHARMACY)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal((100000, 11), BioloSkills.MakeRate(p, BioloSkills.BO_BIONIC_PHARMACY));
        Assert.Null(BioloSkills.MakeRate(p, MeisterSkills.MT_M_MACHINE));
    }

    [Fact]
    public void TheWholeProtectionCoversTheWornPieces()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        p.Inventory.Add(new InventoryItem { Index = 90, NameId = 1201, Amount = 1, Equip = (uint)EquipPos.HandR });
        p.Inventory.Add(new InventoryItem { Index = 91, NameId = 2301, Amount = 1, Equip = (uint)EquipPos.Armor });
        env.Run(() => SkillImpls.Get(BioloSkills.BO_THE_WHOLE_PROTECTION)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(StripSc.CpWeapon));
        Assert.True(p.Sc.Has(StripSc.CpArmor));
        Assert.False(p.Sc.Has(StripSc.CpShield));
        Assert.False(p.Sc.Has(StripSc.CpHelm));

        // in a party the members in range get it
        var mate = env.AddPlayer(12, 10, out _, baseLv: 99);
        mate.Inventory.Add(new InventoryItem { Index = 90, NameId = 2101, Amount = 1, Equip = (uint)EquipPos.HandL });
        p.Character.PartyId = mate.Character.PartyId = 77;
        env.Run(() => SkillImpls.Get(BioloSkills.BO_THE_WHOLE_PROTECTION)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(mate.Sc.Has(StripSc.CpShield));
    }

    [Fact]
    public void AdvanceProtectionNeedsShadowGear()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        var impl = SkillImpls.Get(BioloSkills.BO_ADVANCE_PROTECTION)!;
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(BioloSc.ProtectShadowEquip));
        Assert.True(impl.SkipConsume(p));
        p.Inventory.Add(new InventoryItem { Index = 92, NameId = 24000, Amount = 1, Equip = (uint)EquipPos.ShadowArmor });
        env.Run(() => impl.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(BioloSc.ProtectShadowEquip));
        Assert.False(impl.SkipConsume(p));
    }

    [Fact]
    public void MysteryPowderGivesTheCasterItsStatus()
    {
        var env = new SkillEnv();
        var p = Biolo(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, BioloSkills.BO_MYSTERY_POWDER, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(BioloSc.MysteryPowder));
    }
}
