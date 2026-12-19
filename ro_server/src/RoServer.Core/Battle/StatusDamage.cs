// The status-change part of battle_calc_damage. Ported from rathena src/map/battle.cpp (commit 1c33058), GPL-3.0:
//   battle_calc_damage 1726-1760 (damage increasing effects: SC_AETERNA) and battle_status_block_damage 1283-1305
//   (SC_KYRIE first, then Safety Wall / Pneuma in Skills/SkillUnits.BlockDamage, then SC_AUTOGUARD 1521-1557) and the
//   SC_DEFENDER reduction (1832-1839).
// Only the statuses ported so far are here; the rest of the tsc block (Kaite, Raid, Energy Coat, Steel Body, ...)
// follows with their jobs.
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class StatusDamage
{
    private const int AlHolyLight = 156;

    /// <summary>Damage increasing statuses on the target (battle.cpp:1726-1760): Lex Aeterna doubles one hit.</summary>
    public static long Increase(BattleUnit src, BattleUnit target, long damage, int skillId, int flag = 0)
    {
        if (damage == 0 || target.Unit is not { } bl || bl.Sc.Empty) return damage;
        damage = MagicReflect.KaiteMelee(bl, damage, flag); // RENEWAL: SC_KAITE, 4x from melee (battle.cpp:1733-1736)
        if (bl.Sc.Has(Sc.Aeterna) && skillId != Skills.ProfessorSkills.PF_SOULBURN) // Soul Siphon does not use it (battle.cpp:1743)
        {
            if (src.Type != BlType.Mer || skillId == 0) damage *= 2; // Lex Aeterna only doubles regular attacks from mercenaries
            if (bl.Map is { } map) StatusChange.End(map, bl, Sc.Aeterna);
        }
        if (bl.Sc.Has(RogueSc.Raid)) // RENEWAL (battle.cpp:1754-1759)
            damage += damage * (bl is Mob { Data.Class: Data.MobClass.Boss } ? 15 : 30) / 100;
        return damage;
    }

    /// <summary>
    /// battle_status_block_damage: Kyrie Eleison absorbs weapon hits first, then Safety Wall and Pneuma may block.
    /// True when the hit is blocked (damage 0, ATK_BLOCK).
    /// </summary>
    /// <param name="element">The attack element for SC_IMMUNE_PROPERTY_* (battle.cpp:1305-1378), -1 when not known.</param>
    public static bool Block(Unit target, int flag, ref long damage, int skillId, Unit? src = null, int skillLv = 0, int element = -1)
    {
        if (Skills.ThirdJobHooks2.BlockDamage(target, flag)) return true; // SC_PRESTIGE (battle.cpp:1617-1620)
        if (Skills.NinjaGunHooks.BlockDamage(target, flag, skillId)) return true; // Tatamigaeshi, Utsusemi, Meikyousisui (battle.cpp:1586-1640)
        if (Skills.ClownSkills.BlockDamage(target, flag)) return true; // SC_HERMODE blocks magic (battle.cpp:1585-1586)
        if (target.Sc.Get(Sc.Kyrie) is { } sce && damage > 0 && target.Map is { } map)
        {
            sce.Val2 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
            if ((flag & BfWeapon) != 0 || skillId == MiscAttack.TfThrowStone)
                damage = sce.Val2 >= 0 ? 0 : -sce.Val2;
            if (--sce.Val3 <= 0 || sce.Val2 <= 0 || skillId == AlHolyLight)
                StatusChange.End(map, target, Sc.Kyrie);
        }
        if (Units.MobSkills.ImmuneProperty(target, element)) // SC_IMMUNE_PROPERTY_* (battle.cpp:1305-1378): no damage, not a block
        {
            damage = 0;
            return false;
        }
        Skills.NinjaGunHooks.Barrier(target, ref damage); // SC_P_ALTER (battle.cpp:1380-1389)
        if (target.Map is { } gsMap) ImperialGuardSkills.GuardianShield(gsMap, target, flag, ref damage); // SC_GUARDIAN_S (battle.cpp:1415-1426)
        if (target.Map is { } tkMap && TaekwonHooks.BlockDamage(tkMap, src, target, flag, ref damage)) return true; // Tuna Party, Dimension, Dodge, Kaupe (battle.cpp:1391-1411, 1596-1614)
        // SC_MILLENNIUMSHIELD comes after Safety Wall / Pneuma (battle.cpp:1505-1517, Skills/RuneKnightSkills.cs)
        if (damage <= 0) return false;
        if (SkillUnits.BlockDamage(target, flag, damage)) return true;
        // SC_WHITEIMPRISON comes after Pneuma / Man Hole (battle.cpp:1489-1502)
        if (src is not null && WarlockSkills.WhiteImprisonBlock(src, target, skillId, skillLv, ref damage)) return true;
        if (ThirdJobExtras.BlockDamage(target, damage)) return true;
        return NpcStatusSkills.DamageHeal(target, flag, ref damage); // SC_DAMAGE_HEAL (battle.cpp:1638-1652)
    }

    /// <summary>
    /// battle_status_block_damage, SC_AUTOGUARD (battle.cpp:1521-1557): a weapon hit misses (ATK_MISS), the guard
    /// shows and the target stops for a moment; with SC_SHRINK the attacker may be stunned (RENEWAL).
    /// Left out: the Devotion caster guarding for the devoted, pc_setstand.
    /// </summary>
    public static bool AutoGuard(Unit src, Unit target, int flag, int skillId, int skillLv, IBattleRandom rnd)
    {
        if (target.Sc.Get(Sc.AutoGuard) is not { } sce || (flag & BfWeapon) == 0 || target.Map is not { } map) return false;
        if (rnd.Next(100) >= sce.Val2) return false;
        if (skillId != 0 && map.Data!.Skills.Get(skillId)?.Inf2.Contains("IgnoreAutoGuard") == true) return false;
        // different delay depending on skill level
        var delay = sce.Val1 <= 5 ? 300 : sce.Val1 <= 9 ? 200 : 100;
        var tick = map.Now;
        UnitSkill.NoDamage(map, target, target, SkillIds.CR_AUTOGUARD, sce.Val1);
        Combat.SetWalkDelay(map, target, tick, delay, 1);
        if (target.Sc.Has(Sc.Shrink))
            StatusChange.ScStart1(map, target, src, Sc.Stun, 50, skillLv, UnitSkill.Time2(map, skillId, skillLv));
        return true;
    }

    /// <summary>
    /// battle_do_reflect with battle_calc_return_damage's SC_REFLECTSHIELD part (battle.cpp:5334-5378, 6806-6905): part
    /// of a short range weapon or misc hit comes back to the attacker after the attack motion.
    /// SC_REFLECTDAMAGE: the area reflection (battle_damage_area, battle.cpp:7055-7081) and the attacker's reduction.
    /// Left out: Max Pain, Death Bound here (the short/long_weapon_damage_return item bonuses are ItemReturn),
    /// GvG/BG/PK rates, battle_drain. devotion_rdamage and the Devotion
    /// inheritance rules of battle.cpp:6830-6844 are ported.
    /// </summary>
    public static void Reflect(MapInstance map, BattleFlagType attackType, long damage, int flag, int amotion, Unit src, Unit target, int skillId, long tick)
    {
        // SC_MAXPAIN answers weapon and misc hits before the reflection itself (battle.cpp:5350-5355)
        if (damage != 0 && attackType is BattleFlagType.Weapon or BattleFlagType.Misc) Units.MobSkills.MaxPain(map, target, src, damage, false, flag, tick);
        if (damage == 0 || src == target || target.Sc.Empty || attackType is not (BattleFlagType.Weapon or BattleFlagType.Misc)) return;
        if ((flag & BfShort) == 0 || target is Mob { } tm && (tm.Mode & Data.MobMode.SkillImmune) != 0) return;
        if (NoReturn(src, target, skillId)) return; // SC_WHITEIMPRISON, SC_DARKCROW, SC_KYOMU, SC_HELLS_PLANT (battle.cpp:6809-6819)
        if (target.Sc.Get(Sc.ReflectShield) is not { } rs) return;
        var bc = map.Data?.Battle;
        var skillOnly = bc?.Get("devotion_rdamage_skill_only", 1) ?? 1;
        // battle.cpp:6830-6840: a Reflect Shield passed on by Devotion (val4) reflects no normal attacks with
        // devotion_rdamage_skill_only, and nothing once the Crusader is out of range
        if (target.Sc.Get(Skills.Devotion.Sc) is { } sced && map.Find(sced.Val1) is Player dp && Skills.Devotion.Links(dp)[sced.Val2] == target.Id
            && ((skillId == 0 && skillOnly != 0 && rs.Val4 != 0) || !Combat.CheckDistance(target, dp, sced.Val3)))
            return;
        if (skillId is 485 /* WS_CARTTERMINATION */) return;
        if (skillId == 0 && skillOnly != 0 && rs.Val4 != 0) return; // battle.cpp:6843-6844
        var rdamage = damage * rs.Val2 / 100;
        if (rdamage <= 0) return;
        if (SkillDamageAdjust.Rate(src, target, skillId, map.Data) is var sdRate and not 0) rdamage += rdamage * sdRate / 100; // battle.cpp:6879-6883
        // battle.cpp:6885-6903: the attacker's reduce_damage_return and SC_REFLECTDAMAGE (status_reflect) cut what comes back
        long reduce = src is Player rsd ? rsd.Status?.Bonus.ReduceDamageReturn ?? 0 : 0;
        if (src.Sc.Get(Skills.RoyalGuardSc.ReflectDamage) is { } srd) reduce += srd.Val2;
        reduce += VenomBleedReduce(src); // battle.cpp:6893-6895
        if (src.Sc.Has(MagicReflect.ScRefTPotion)) reduce += 100; // battle.cpp:6896-6897
        rdamage -= rdamage * Math.Min(100, reduce) / 100;
        rdamage = Math.Max(rdamage, 1);
        rdamage = Math.Min(rdamage, Math.Max(1, (long)Combat.StatusOf(target).MaxHp)); // cap_value(rdamage, 1, max_hp)
        if (src.Sc.Has(Skills.RuneKnightSc.VitalityActivation)) rdamage /= 2; // battle_do_reflect (battle.cpp:5364-5365)
        var dmotion = Combat.StatusOf(src).Dmotion;
        // battle.cpp:5366-5367: under SC_REFLECTDAMAGE a weapon hit is reflected on every enemy around (battle_damage_area)
        if (attackType == BattleFlagType.Weapon && target.Sc.Has(Skills.RoyalGuardSc.ReflectDamage))
        {
            var splash = map.Data?.Skills.Get(Skills.RoyalGuardSkills.LG_REFLECTDAMAGE)?.GetSplash(1) ?? 0;
            var rd = rdamage;
            Skills.SkillAttack.ForEachInShootRange(map, target, splash, target, Skills.SkillFlag.BctEnemy, bl =>
            {
                if (bl == target || bl is Mob { } bm && ((bm.Mode & Data.MobMode.SkillImmune) != 0 || bm.Data.Id == 1288 /* MOBID_EMPERIUM */)) return;
                Combat.ClifDamage(map, bl, bl, tick, amotion, dmotion, rd, 1, DamageType.Endure, 0, false);
                map.Actor.AddTimer(tick + Math.Max(amotion, 1), now =>
                {
                    if (bl.Map != map || bl.IsDead) return;
                    Combat.BattleDamage(map, target, bl, rd, 1, DamageLevel.Def, now);
                });
            });
            return;
        }
        // battle_check_devotion (battle.cpp:5083-5092): with devotion_rdamage % the attacker's Crusader takes the reflection
        var dbl = CheckDevotion(map, src);
        var hit = dbl ?? src;
        Combat.ClifDamage(map, src, hit, tick, amotion, dmotion, rdamage, 1, DamageType.Endure, 0, false);
        map.Actor.AddTimer(tick + Math.Max(amotion, 1), now =>
        {
            if (hit.Map != map || hit.IsDead) return;
            Combat.BattleDamage(map, target, hit, rdamage, 1, DamageLevel.Def, now);
        });
    }

    /// <summary>
    /// battle_calc_attack_gvg_bg's item reflection: a player target with bShortWeaponDamageReturn / bLongWeaponDamageReturn sends
    /// part of a weapon hit back (battle_calc_return_damage with status_reflect false), before any map rate. The attacker's
    /// bReduceDamageReturn, SC_VENOMBLEED and SC_REF_T_POTION cut it; NoReturn has the early outs. Left out: the GvG/BG/PvP rates. skill_damage_db applies (battle.cpp:6879-6883).
    /// </summary>
    // Ported from rathena src/map/battle.cpp:5102-5124 and 6806-6911 (commit 1c33058), GPL-3.0
    public static void ItemReturn(MapInstance map, long damage, int flag, int amotion, Unit src, Unit target, long tick, int skillId = 0)
    {
        if (damage == 0 || src == target || target is not Player tsd || NoReturn(src, target, skillId)) return; // battle.cpp:6809-6819
        var b = StatusCalcPort.BonusOf(tsd);
        var rdamage = (flag & BfShort) != 0 ? damage * b.ShortWeaponDamageReturn / 100 : damage * b.LongWeaponDamageReturn / 100;
        if (SkillDamageAdjust.Rate(src, target, skillId, map.Data) is var sdRate and not 0) rdamage += rdamage * sdRate / 100; // battle.cpp:6879-6883
        long reduce = src is Player rsd ? StatusCalcPort.BonusOf(rsd).ReduceDamageReturn : 0;
        reduce += VenomBleedReduce(src); // battle.cpp:6893-6895
        if (src.Sc.Has(MagicReflect.ScRefTPotion)) reduce += 100;
        if (rdamage > 0)
        {
            rdamage -= rdamage * Math.Min(100, reduce) / 100;
            rdamage = Math.Max(rdamage, 1);
        }
        if (rdamage <= 0) return; // no reflecting damage calculated
        rdamage = Math.Min(rdamage, Math.Max(1, (long)Combat.StatusOf(target).MaxHp)); // cap_value(rdamage, 1, max_hp)
        var hit = CheckDevotion(map, src) ?? src;
        Combat.ClifDamage(map, src, hit, tick, amotion, Combat.StatusOf(src).Dmotion, rdamage, 1, DamageType.Endure, 0, false);
        ItemDrain.Apply(map, tsd, src, rdamage, rdamage);
        map.Actor.AddTimer(tick + Math.Max(amotion, 1), now =>
        {
            if (hit.Map != map || hit.IsDead) return;
            Combat.BattleDamage(map, target, hit, rdamage, 1, DamageLevel.Def, now);
        });
        Skills.SkillAttack.AdditionalEffect(map, target, hit, Skills.SkillIds.CR_REFLECTSHIELD, 1, 0x1 | BfShort | 0x200, DamageLevel.Def, tick);
    }

    /// <summary>battle_calc_return_damage's early outs: the target under SC_WHITEIMPRISON, SC_DARKCROW or SC_KYOMU reflects
    /// nothing, nor does Hell's Plant's hit while its caster has SC_HELLS_PLANT (battle.cpp:6809-6819).</summary>
    public static bool NoReturn(Unit src, Unit target, int skillId)
    {
        if (!target.Sc.Empty && (target.Sc.Has(Skills.WarlockSc.WhiteImprison) || target.Sc.Has(Skills.GuillotineCrossSkills.ScDarkCrow)
            || Skills.NinjaGunHooks.NoReflect(target)))
            return true;
        return skillId == Skills.GeneticSkills.GN_HELLS_PLANT_ATK && src.Sc.Has(Skills.GeneticSc.HellsPlant);
    }

    /// <summary>battle_calc_return_damage: the attacker's SC_VENOMBLEED (not the caster's own, val3 0) cuts val2 % of what
    /// comes back (battle.cpp:6893-6895).</summary>
    private static long VenomBleedReduce(Unit src) =>
        src.Sc.Get(Skills.GuillotineCrossSkills.ScVenomBleed) is { Val3: 0 } vb ? vb.Val2 : 0;

    /// <summary>battle_check_devotion: the Crusader devoting bl when devotion_rdamage &gt; rnd() % 100 (default 0: never).</summary>
    // Ported from rathena src/map/battle.cpp:5083-5092 (commit 1c33058), GPL-3.0
    public static Unit? CheckDevotion(MapInstance map, Unit bl)
    {
        var rate = map.Data?.Battle.Get("devotion_rdamage", 0) ?? 0;
        if (rate == 0 || rate <= map.Random.Next(100)) return null;
        return bl.Sc.Get(Skills.Devotion.Sc) is { } sce ? map.Find(sce.Val1) : null;
    }

    /// <summary>battle_calc_damage's tsc reductions (battle.cpp:1832-1839): SC_DEFENDER against long range weapon hits.</summary>
    public static long Reduce(Unit target, int flag, long damage, int skillId, Unit? src = null, IBattleRandom? rnd = null)
    {
        if (damage <= 0 || target.Sc.Empty) return damage;
        const int bfLong = 0x40;
        if (target.Sc.Get(Sc.Defender) is { } def && skillId != 526 /* NJ_ZENYNAGE (KO_MUCHANAGE is not a skill here yet) */ && (flag & (bfLong | BfWeapon)) == (bfLong | BfWeapon))
            damage -= damage * def.Val2 / 100;
        damage = Skills.ThirdJobHooks2.TargetDamage(target, damage, flag); // SC_SOUNDOFDESTRUCTION, SC_SPORE_EXPLOSION, SC_SMOKEPOWDER (battle.cpp:1795-1867)
        damage = Skills.GuillotineCrossSkills.DarkCrow(target, damage, flag); // SC_DARKCROW (battle.cpp:1797-1806)
        damage = Skills.MeisterSkills.TargetDamage(target, damage, flag); // SC_RUSH_QUAKE1 (battle.cpp:1810-1812)
        damage = Skills.ShadowCrossSkills.TargetDamage(target, damage); // SC_SHADOW_SCAR (battle.cpp:1814-1815)
        damage = Skills.ExpandedJobHooks.TargetDamage(target, damage, flag); // SC_SHADOW_CLOCK (battle.cpp:1828-1830)
        damage = Skills.TaekwonHooks.TargetDamage(target, damage); // SC_SU_STOOP (battle.cpp:1872-1873)
        damage = Skills.ProfessorSkills.FogWallDamage(target, damage, flag, skillId); // SC_FOGWALL (battle.cpp:1844-1849)
        damage = Skills.NpcStatusSkills.TargetDamage(target, damage, flag); // SC_ARMORCHANGE, SC_ARMOR, SC_RELIEVE_ON (battle.cpp:1854-1877, 2042-2043)
        damage = Skills.ClassicGapSkills.EnergyCoat(target, damage, flag, skillId); // SC_ENERGYCOAT (battle.cpp:1879-1894)
        damage = Skills.HomunSSkills.TargetDamage(target, src, damage, rnd); // Granitic Armor, Pain Killer, Magma Flow, spheres (battle.cpp:1896-1905, 1949-1953)
        if (src is not null) Skills.RuneKnightSkills.StoneHardSkinHit(src, target, damage, flag); // any attack type (battle.cpp:1907-1912)
        // RENEWAL: Steel Body reduces all incoming damage to 1/10 (battle.cpp:1921-1924)
        if (target.Sc.Has(MonkSc.SteelBody)) damage = damage > 10 ? damage / 10 : 1;
        return damage;
    }
}
