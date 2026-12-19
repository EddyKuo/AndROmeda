// Race2 (mob_db RaceGroups) bonuses and the cheaper item bonuses read since: misc cardfix, no_*_damage, absorb,
// race statuses, Magic Gear Fuel, HP / SP vanish. The rathena lines are in the code under test.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using Xunit;

namespace RoServer.Core.Tests;

public sealed class ItemBonusRace2Tests
{
    private const int JobMage = 2;
    private const int Rc2Orc = 3; // e_race2 RC2_ORC (map.hpp)

    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private static Player Mage(SkillEnv env)
    {
        var p = env.AddPlayer(10, 10, out _, job: JobMage, baseLv: 50, intStat: 60, dex: 40);
        env.Learn(p, SkillIds.MG_FIREBOLT, 10);
        return p;
    }

    // ---- race2 ----

    [Fact]
    public void MobDbRaceGroupsAreLoaded()
    {
        var env = new SkillEnv();
        Assert.Contains(Rc2Orc, env.Data.Mobs.Get("ORK_WARRIOR")!.Race2);
        Assert.Empty(env.Data.Mobs.Get("PORING")!.Race2);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        Assert.Contains(Rc2Orc, MagicCardFix.Race2(mob));
    }

    [Fact]
    public void MagicAddRace2AndIgnoreMdefRace2RaiseMagicDamage()
    {
        var env = new SkillEnv();
        var p = Mage(env);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        long Dmg() => MagicAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom(), SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        var before = Dmg();
        p.Status.Bonus.MagicAddRace2[Rc2Orc + 1] += 20; // another group: no change
        Assert.Equal(before, Dmg());
        p.Status.Bonus.MagicAddRace2[Rc2Orc] += 20;
        var added = Dmg();
        Assert.True(added > before * 11 / 10);
        p.Status.Bonus.IgnoreMdefByRace2[Rc2Orc] += 100;
        Assert.True(Dmg() >= added);
    }

    [Fact]
    public void AddRace2AndSubRace2()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50, dex: 99);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        // Renewal cardfix scales the weapon ATK only: hold a Knife
        p.Inventory.Add(new InventoryItem { NameId = 1201, Amount = 1, Equip = (uint)EquipPos.HandR, Cards = new int[4] });
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        long Hit() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new ZeroRandom()).Total;
        var before = Hit();
        Assert.True(before > 0);
        var r = Combat.Side(mob).Race;
        p.Status.Bonus.RightWeapon.AddRace[r] += 50;
        var withRace = Hit();
        Assert.True(withRace > before);
        p.Status.Bonus.RightWeapon.AddRace[r] -= 50;
        p.Status.Bonus.RightWeapon.AddRace2[Rc2Orc] += 50;
        Assert.Equal(withRace, Hit()); // +50% by race2 = +50% by race

        // subrace2: the target's resistance to the attacker's race2 (here through the misc cardfix)
        long Taken() => MagicCardFix.CalcMisc(Combat.Side(mob), Combat.Side(p), env.Data, 0, 1000, BonusDims.BfMisc | BonusDims.BfShort, false, false, false);
        Assert.Equal(1000, Taken());
        p.Status.Bonus.SubRace2[Rc2Orc] += 50;
        Assert.Equal(500, Taken());
    }

    // ---- misc cardfix, no damage, absorb ----

    [Fact]
    public void MiscAtkDefCutsMiscDamage()
    {
        var env = new SkillEnv();
        var src = env.AddPlayer(10, 10, out _);
        var target = env.AddPlayer(12, 10, out _);
        long Fix() => MagicCardFix.CalcMisc(Combat.Side(src), Combat.Side(target), env.Data, 0, 1000, BonusDims.BfMisc | BonusDims.BfShort, false, false, false);
        Assert.Equal(1000, Fix());
        target.Status.Bonus.MiscDefRate += 20;
        Assert.Equal(800, Fix());
    }

    [Fact]
    public void NoDamageBonusesCutTheirAttackType()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(10, 10, out _);
        t.Status.Bonus.NoWeaponDamage = 30;
        t.Status.Bonus.NoMiscDamage = 100;
        var side = Combat.Side(t);
        Assert.Equal(700, ItemDefense.NoDamage(side, 1000, BonusDims.BfWeapon));
        Assert.Equal(1000, ItemDefense.NoDamage(side, 1000, BonusDims.BfMagic));
        Assert.Equal(0, ItemDefense.NoDamage(side, 1000, BonusDims.BfMisc));
    }

    [Fact]
    public void AbsorbDmgMaxHpTakesOffWhatIsAboveThePercent()
    {
        var env = new SkillEnv();
        var t = env.AddPlayer(10, 10, out _);
        var maxHp = t.Status.MaxHp;
        var side = Combat.Side(t);
        Assert.Equal((maxHp, 0L), ItemDefense.Absorb(side, maxHp, 0));
        t.Status.Bonus.AbsorbDmgMaxHp = 10;
        var cut = maxHp - maxHp * 10 / 100;
        Assert.Equal((cut, 0L), ItemDefense.Absorb(side, maxHp, 0));
        Assert.Equal((0L, cut), ItemDefense.Absorb(side, 0, maxHp));
        t.Status.Bonus.AbsorbDmgMaxHp = 0;
        t.Status.Bonus.AbsorbDmgMaxHp2 = 10;
        Assert.Equal(((long)maxHp * 10 / 100, 0L), ItemDefense.Absorb(side, maxHp, 0));
        var (d1, d2) = ItemDefense.Absorb(side, maxHp, maxHp); // both hands: the left hand gets at least 1
        Assert.True(d2 >= 1);
        Assert.Equal((long)maxHp * 10 / 100, d1 + d2);
    }

    // ---- race statuses, fuel, vanish ----

    [Fact]
    public void SetDefRaceStartsDefSetOnAPlayerHitByANormalAttack()
    {
        var env = new SkillEnv();
        var sd = env.AddPlayer(10, 10, out _);
        var t = env.AddPlayer(11, 10, out _);
        var race = Combat.Side(t).Race;
        sd.Status.Bonus.DefSetRace[race] = (7, 10000, 5000);
        sd.Status.Bonus.NoRecoverStateRace[race] = (0, 10000, 5000);
        env.Run(() => ItemAutoEffects.RaceStatuses(env.Map, sd, t, SkillIds.MG_FIREBOLT)); // skills do not trigger it
        Assert.False(t.Sc.Has(556));
        env.Run(() => ItemAutoEffects.RaceStatuses(env.Map, sd, t, 0));
        Assert.True(t.Sc.Has(556)); // SC_DEFSET
        Assert.True(t.Sc.Has(627)); // SC_NORECOVER_STATE
        Assert.Equal(7, t.Sc.Get(556)!.Val1);
    }

    [Fact]
    public void NoMadoFuelDropsTheMagicGearFuelRequirement()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var sk = env.Data.Skills.Get(env.Data.Skills.IdOf("NC_FLAMELAUNCHER"))!;
        Assert.Contains(UnitSkill.Requirement(p, sk, 1).Items, it => it.Item == 6146);
        p.Status.Bonus.NoMadoFuel = true;
        Assert.DoesNotContain(UnitSkill.Requirement(p, sk, 1).Items, it => it.Item == 6146);
    }

    [Fact]
    public void HpVanishRateTakesAPercentWithoutKilling()
    {
        var env = new SkillEnv();
        var sd = env.AddPlayer(10, 10, out _);
        var t = env.AddPlayer(11, 10, out _);
        sd.Status.Bonus.HpVanish.Add(new VanishBonus { Rate = 1000, Per = 10, Flag = BonusDims.BfWeapon | BonusDims.BfShort | BonusDims.BfNormal });
        var hp = t.Character.Hp;
        env.Run(() => ItemVanish.Vanish(env.Map, sd, t, BonusDims.BfMagic | BonusDims.BfShort | BonusDims.BfSkill)); // other attack type
        Assert.Equal(hp, t.Character.Hp);
        env.Run(() => ItemVanish.Vanish(env.Map, sd, t, BonusDims.BfWeapon | BonusDims.BfShort | BonusDims.BfNormal));
        Assert.Equal(hp - Math.Max(1, t.Status.MaxHp * 10 / 100), t.Character.Hp);
        sd.Status.Bonus.HpVanish[0].Per = 100;
        env.Run(() => ItemVanish.Vanish(env.Map, sd, t, BonusDims.BfWeapon | BonusDims.BfShort | BonusDims.BfNormal));
        Assert.Equal(1, t.Character.Hp); // never kills
    }

    [Fact]
    public void HpVanishRaceRateSetsTheNormalAttackDamage()
    {
        var env = new SkillEnv();
        var sd = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 11, 10);
        var race = Combat.Side(mob).Race;
        Assert.Null(env.Run(() => ItemVanish.Vellum(env.Map, sd, mob)));
        sd.Status.Bonus.HpVanishRace[race] = (1000, 5);
        Assert.Equal((long)mob.MaxHp * 5 / 100, env.Run(() => ItemVanish.Vellum(env.Map, sd, mob)));
    }
}
