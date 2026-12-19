using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Genetic skills (Skills/GeneticSkills.cs).</summary>
public sealed class GeneticSkillTests
{
    private const short JobGenetic = 4071;

    private static BattleUnit Side(Unit u, int level, int intStat = 0) => new(u, BlType.Pc, new StatusData { Int = intStat }, level, 0, 0, 1, 1);

    private static Player Genetic(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobGenetic, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("AM_") || s.Name.StartsWith("GN_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    [Theory]
    [InlineData(GeneticSkills.GN_CART_TORNADO, 5, 1000)]      // 200 * 5, no cart
    [InlineData(GeneticSkills.GN_CARTCANNON, 5, 1283)]        // 250 * 5 + 2 * INT 100 / 6
    [InlineData(GeneticSkills.GN_SPORE_EXPLOSION, 5, 1400)]   // 400 + 200 * 5
    [InlineData(GeneticSkills.GN_CRAZYWEED_ATK, 5, 1200)]     // 700 + 100 * 5
    [InlineData(GeneticSkills.GN_DEMONIC_FIRE, 5, 210)]       // 10 + 20 * 5
    [InlineData(GeneticSkills.GN_DEMONIC_FIRE, 22, 1150)]     // Fire Expansion lv 2: 10 + 20 * 2 + INT * 10
    public void Ratios(int skillId, int lv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobGenetic, baseLv: 100);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, 100, 100), Side(p, 100), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void ThornTrapHoldsItsFirstTarget()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 14, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_THORNS_TRAP)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.Sc.Has(GeneticSc.ThornsTrap));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_THORNS_TRAP);
        Assert.Equal(mob.Id, g.Val2);
    }

    [Fact]
    public void DemonicFireBurnsAndFireExpansionTwoBlowsItUp()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 14, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_DEMONIC_FIRE)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_FIRE_EXPANSION)!.CastEndPos2(env.Map, p, 14, 10, 2, env.Clock.NowMs, 0));
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == GeneticSkills.GN_DEMONIC_FIRE && g.Units.Any(u => u.Alive && u.X == 14 && u.Y == 10));
    }

    [Fact]
    public void FireExpansionThreeTurnsTheFireIntoSmoke()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_DEMONIC_FIRE)!.CastEndPos2(env.Map, p, 14, 10, 5, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_FIRE_EXPANSION)!.CastEndPos2(env.Map, p, 14, 10, 3, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == GeneticSkills.GN_FIRE_EXPANSION_SMOKE_POWDER);
    }

    [Fact]
    public void CrazyWeedDropsSeveralPlants()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_CRAZYWEED)!.CastEndPos2(env.Map, p, 15, 15, 10, env.Clock.NowMs, 0));
        var seen = new HashSet<SkillUnitGroup>();
        for (var t = 0; t < 1500; t += 50)
        {
            env.Advance(50);
            foreach (var g in SkillUnits.Groups(env.Map).Where(g => g.SkillId == GeneticSkills.GN_CRAZYWEED_ATK)) seen.Add(g);
        }
        Assert.InRange(seen.Count, 1, 8); // 3 + 10 / 2 = 8, cells on walls are skipped
    }

    [Fact]
    public void HellsPlantHitsAroundEveryThirdOfASecond()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        var mob = env.AddMob("ORC_ZOMBIE", 11, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_HELLS_PLANT)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(GeneticSc.HellsPlant));
        env.Advance(1000); // the first hit 333 ms in, the damage lands after the attack motion
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void MandragoraLowersInt()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        var t = env.AddPlayer(11, 10, out _, intStat: 50);
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, GeneticSc.Mandragora, 100, 5, 10_000));
        Assert.Equal(20, GeneticSkills.IntDown(t.Sc));
    }

    [Fact]
    public void SmokePowderCutsRangedWeaponHits()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(11, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, GeneticSc.SmokePowder, 100, 1, 10_000));
        Assert.Equal(50, GeneticSkills.TargetDamage(t, 100, 0x41)); // BF_WEAPON|BF_LONG
        Assert.Equal(85, GeneticSkills.TargetDamage(t, 100, 0x11)); // BF_WEAPON|BF_SHORT
    }

    [Fact]
    public void WallOfThornPlacesARingWithHpAndHits()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 15, 15, 5, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN);
        Assert.Equal(GeneticSkills.UntWallOfThorn, g.UnitId);
        Assert.Equal(16, g.Units.Count); // skill.cpp:14274-14281
        Assert.DoesNotContain(g.Units, u => u.X == 15 && u.Y == 15); // the middle stays open
        Assert.All(g.Units, u => { Assert.Equal(12000, u.Val1); Assert.Equal(20, u.Val2); }); // 2000 + 2000 * 5, 20 hits
        Assert.Equal((15 << 16) | 15, g.Val3);
    }

    [Fact]
    public void WallOfThornPushesAndHitsAMonsterOnIt()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 20, 20, 5, env.Clock.NowMs, 0));
        var mob = env.AddMob("ORC_ZOMBIE", 18, 20); // on the west side of the ring
        var hp = Combat.Hp(mob);
        env.Advance(600);
        Assert.True(mob.X != 18 || mob.Y != 20 || Combat.Hp(mob) < hp);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp); // the timer skill hit lands 100 ms after the push
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN);
        Assert.Contains(g.Units, u => u.Val2 < 20);
    }

    [Fact]
    public void WallOfThornCellBreaksWhenItsHpRunsOut()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 20, 20, 1, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN);
        var cell = g.Units[0];
        env.Run(() => SkillUnitBlocks.Damage(env.Map, p, SkillUnitBlocks.Of(env.Map, cell)!, 5000)); // 4000 HP at level 1
        env.Advance(200);
        Assert.False(cell.Alive);
        Assert.Equal(15, g.Units.Count(u => u.Alive));
    }

    [Fact]
    public void WallOfThornTurnsIntoFireWallOnAFireHit()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 20, 20, 3, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN);
        var su = env.Run(() => SkillUnitBlocks.Of(env.Map, g.Units[0])!);
        Assert.True(env.Run(() => GeneticSkills.WallFireHit(su, 3))); // ELE_FIRE
        Assert.Equal(-1, g.Val3);
        var fire = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN && x != g);
        Assert.Equal(SkillUnits.UntFireWall, fire.UnitId);
        Assert.Equal(3000, fire.Limit);
        Assert.False(env.Run(() => GeneticSkills.WallFireHit(su, 3))); // burned already: no damage
        Assert.True(env.Run(() => GeneticSkills.WallFireHit(su, 1))); // other elements do not care
        env.Advance(200);
        Assert.DoesNotContain(g, SkillUnits.Groups(env.Map)); // val3 < 0: the wall goes (skill.cpp:12407-12410)
    }

    [Fact]
    public void WallOfThornCanBeTargetedButNotByCartCannon()
    {
        var env = new SkillEnv();
        var p = Genetic(env, 10, 10);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 20, 20, 1, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == GeneticSkills.GN_WALLOFTHORN);
        var su = env.Run(() => SkillUnitBlocks.Of(env.Map, g.Units[0])!);
        Assert.True(SkillUnitBlocks.CheckTarget(p, su, SkillFlag.BctEnemy, GeneticSkills.GN_CART_TORNADO));
        Assert.False(SkillUnitBlocks.CheckTarget(p, su, SkillFlag.BctEnemy, GeneticSkills.GN_CARTCANNON));
    }

    private static Player Slinger(SkillEnv env, int ammoId)
    {
        var p = Genetic(env, 10, 10);
        p.Inventory.Add(new RoServer.Core.Items.InventoryItem { Index = 0, NameId = ammoId, Amount = 10, Identify = true, Equip = (uint)RoServer.Core.Data.EquipPos.Ammo });
        return p;
    }

    [Theory]
    [InlineData(13260, 400)] // Apple Bomb: 100 + 200 + STR 1 + DEX 99
    [InlineData(13264, 977)] // Banana Bomb: 100 + 777 + STR + DEX
    public void SlingItemRatioFollowsTheBomb(int bomb, int expected)
    {
        var env = new SkillEnv();
        var p = Slinger(env, bomb);
        p.SkillState.ItemId = bomb;
        var ratio = 100;
        var src = new BattleUnit(p, BlType.Pc, new StatusData { Str = 1, Dex = 99 }, 99, 0, 0, 1, 1);
        SkillImpls.Get(GeneticSkills.GN_SLINGITEM_RANGEMELEEATK)!.CalculateSkillRatio(src, Side(p, 99), 1, ref ratio, 0);
        Assert.Equal(expected, ratio); // RE_LVL_DMOD(100) changes nothing up to base level 99
    }

    [Fact]
    public void SlingItemThrowsABombAtAnEnemy()
    {
        var env = new SkillEnv();
        var p = Slinger(env, 13261); // Coconut Bomb
        var mob = env.AddMob("ORC_ZOMBIE", 13, 10);
        var hp = Combat.Hp(mob);
        p.SkillState.ArrowAtk = true; // set by the requirement check at cast begin
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, GeneticSkills.GN_SLINGITEM, 1, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        Assert.Equal(9, p.Inventory.Single(i => i.NameId == 13261).Amount); // AmmoAmount 1
    }

    [Fact]
    public void SlingItemThrownPotionRaisesTheTargetsMaxHp()
    {
        var env = new SkillEnv();
        var p = Slinger(env, 13275); // HP Increase Potion (Small) to throw
        var t = env.AddPlayer(12, 10, out _, baseLv: 50);
        var before = t.Status.MaxHp;
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_SLINGITEM)!.CastEndNoDamageId(env.Map, p, t, 1, env.Clock.NowMs, 0));
        var sce = t.Sc.Get(GeneticSc.PromoteHealthReserch);
        Assert.NotNull(sce);
        Assert.Equal(1000 - 500 + 99 * 10 / 3, sce!.Val3); // the thrower's level
        Assert.Equal(sce.Val3, GeneticSkills.MaxHpFix(t.Sc));
        Assert.True(t.Status.MaxHp >= before);
    }

    [Fact]
    public void MelonAndBananaBombStatuses()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(12, 10, out _);
        env.Run(() => StatusChange.ScStart4(env.Map, t, t, GeneticSc.MelonBomb, 100, 1, 70, 35, 0, 10_000));
        Assert.Equal(70, GeneticSkills.Slow(t.Sc));
        Assert.Equal(-35, GeneticSkills.AspdBonus(t.Sc));
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, GeneticSc.BananaBomb, 100, 1, 10_000));
        Assert.Equal(75, GeneticSkills.LukDown(t.Sc));
    }
}
