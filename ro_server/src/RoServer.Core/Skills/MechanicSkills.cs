// Mechanic skills. Ported from rathena src/map/skills/merchant/armcannon.cpp, boostknuckle.cpp, vulcanarm.cpp,
// flamelauncher.cpp, coldslower.cpp, axeboomerang.cpp, powerswing.cpp, axetornado.cpp, pilebunker.cpp,
// selfdestruction.cpp, infraredscan.cpp, analyze.cpp, neutralbarrier.cpp, stealthfield.cpp, magneticfield.cpp, repair.cpp,
// frontsideslide.cpp, backsideslide.cpp, emergencycool.cpp and skill_factory_merchant.cpp:310-363 (NC_ACCELERATION,
// NC_HOVERING, NC_SHAPESHIFT are StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   Mado Gear: skill.cpp:8331-8337 (only AllowOnMado skills), 9108-9113 (ST_MADO), 9165-9215 (Equipment items: the
//   NC_ devices only need to be carried), 9864-9867 (Shape Shift / Repair also take the last ItemCost entry);
//   pc.cpp pc_overheat 13126-13139, battle.cpp:2033-2035 (every hit dealt on a Mado Gear heats it, fire hits by 3);
//   status.cpp: SC_OVERHEAT / SC_OVERHEAT_LIMITPOINT 12528-12533 and 14766-14794 (cooling, the NC_MAINFRAME limits and
//   1 % HP a second while overheated), the Mado speed 8028-8039 (NC_MADOLICENCE, SC_ACCELERATION), max weight + 15000
//   3688-3689, NC_MAINFRAME DEF 4583-4584;
//   SC_ANALYZE 7812-7813 / 7898-7899 / 7958-7959 / 8001-8002, SC_NEUTRALBARRIER 12554-12557 / 7814-7815 / 7956-7957 and
//   battle.cpp:3255-3256 (ranged weapon hits miss), SC_INFRAREDSCAN 7687-7688 (FLEE), SC_STEALTHFIELD 12530-12533 /
//   8112-8113 (speed), SC_HOVERING 8171-8172 (speed) and skill.cpp:6398-6399 / 6747-6748 (IgnoreHovering ground units),
//   SC_STEALTHFIELD_MASTER 12534-12537 / 14989-14996, SC_NEUTRALBARRIER_MASTER / SC_STEALTHFIELD_MASTER end 13856-13864,
//   SC_MAGNETICFIELD 12166-12169 / 14796-14808 and its move lock 5616-5619;
//   the barrier units: skill.cpp:6661-6671 (onplace), 7743-7745 (onleft), 12038-12062 (skill_delunitgroup);
//   NC_SELFDESTRUCTION base damage battle.cpp:4100-4110, NC_ARMSCANNON arrow ATK as mastery 3842-3848 (RENEWAL).
// NC_RESEARCHFE's soft DEF against fire / earth monsters (battle.cpp:4822-4824) is in WeaponAttack.cs.
// Coverage: NC_BOOSTKNUCKLE, NC_PILEBUNKER, NC_VULCANARM, NC_FLAMELAUNCHER, NC_COLDSLOWER, NC_ARMSCANNON,
// NC_ACCELERATION, NC_HOVERING, NC_F_SIDESLIDE, NC_B_SIDESLIDE, NC_SELFDESTRUCTION, NC_SHAPESHIFT, NC_EMERGENCYCOOL,
// NC_INFRAREDSCAN, NC_ANALYZE, NC_MAGNETICFIELD, NC_NEUTRALBARRIER, NC_STEALTHFIELD, NC_REPAIR, NC_AXEBOOMERANG,
// NC_POWERSWING, NC_AXETORNADO. NC_MADOLICENCE, NC_MAINFRAME, NC_TRAININGAXE, NC_RESEARCHFE are passives: their mastery ATK
// (battle.cpp battle_addmastery 2297-2300, 2363-2371) and the Training Axe HIT (status.cpp:4500-4503) are in Mastery / CalcPlayer.
// FAW: NC_SILVERSNIPER (fawsilversniper.cpp), NC_MAGICDECOY (fawmagicdecoy.cpp, clif_magicdecoy_list clif.cpp:19723-19753,
// skill_magicdecoy skill.cpp:13643-13685 through CZ_REQ_MAKINGARROW), NC_DISJOINT (fawremoval.cpp), their status
// (status.cpp:2952-2973), summon limit (skill.cpp:9418-9436) and target rule (battle.cpp:7933, Units/MobSummons.cs).
// SC_SHAPESHIFT's element (status.cpp:11926-11933, 8790-8791, 8818-8819). The hidden part of SC_STEALTHFIELD
// (status_check_visibility 2327 / 2340 in Combat.CheckVisibility, status_check_skilluse 2252 for targeted skills).
// NC_MAGMA_ERUPTION / NC_MAGMA_ERUPTION_DOTDAMAGE (magmaeruption.cpp, the delayed unit skill.cpp:3941-3944, UNT_MAGMA_ERUPTION
// skill.cpp:7532-7538, the eruption damage Battle/MiscAttack.cs). Neutral Barrier also makes ranged misc / ignore-flee hits
// miss in battle_status_block_damage (battle.cpp:1562-1568, via ThirdJobHooks2.BlockDamage). skill_usave (skill.cpp:11952-11968,
// 14061-14092, clif.cpp:11163): a barrier or stealth field taken down by a warp on the same map (the master statuses are
// RemoveOnChangeMap, unit.cpp:3613) is put back at the next load end (Skills/SkillUsave.cs, Status/StatusMapChange.cs).
// The fourth-job SC_ABR_DUAL_CANNON / SC_ABR_BATTLE_WARIOR boosts: armcannon.cpp, boostknuckle.cpp, vulcanarm.cpp,
// powerswing.cpp (ModifyDamageData and the ratio).
// AI_FAW has no think rules of its own in rathena: besides the summon setup it only appears in battle_check_target
// (battle.cpp:7933, Units/MobSummons.cs); the rest is the mob_db AI type and the shared summon rules.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Mechanic sc_type values (status.hpp).</summary>
public static class MechanicSc
{
    public const int Freeze = 1, Stun = 2, Hiding = 24, Cloaking = 25, Kyrie = 39, AutoGuard = 76, Defender = 80, Assumptio = 115,
        SteelBody = 136, Burning = 310, Freezing = 311, MillenniumShield = 314, Camouflage = 348, Acceleration = 349, Hovering = 350,
        ShapeShift = 351, InfraredScan = 352, Analyze = 353, MagneticField = 354, NeutralBarrier = 355, NeutralBarrierMaster = 356,
        StealthField = 357, StealthFieldMaster = 358, Overheat = 359, OverheatLimitPoint = 360, CloakingExceed = 364,
        ReflectDamage = 376, Prestige = 382, Banding = 383, GtChange = 419, GtRevitalize = 420, ShadowForm = 448, NewMoon = 713,
        AxeStomp = 807;
}

public static class MechanicSkills
{
    public const int NC_MADOLICENCE = 2255, NC_BOOSTKNUCKLE = 2256, NC_PILEBUNKER = 2257, NC_VULCANARM = 2258, NC_FLAMELAUNCHER = 2259,
        NC_COLDSLOWER = 2260, NC_ARMSCANNON = 2261, NC_ACCELERATION = 2262, NC_HOVERING = 2263, NC_F_SIDESLIDE = 2264,
        NC_B_SIDESLIDE = 2265, NC_MAINFRAME = 2266, NC_SELFDESTRUCTION = 2267, NC_SHAPESHIFT = 2268, NC_EMERGENCYCOOL = 2269,
        NC_INFRAREDSCAN = 2270, NC_ANALYZE = 2271, NC_MAGNETICFIELD = 2272, NC_NEUTRALBARRIER = 2273, NC_STEALTHFIELD = 2274,
        NC_REPAIR = 2275, NC_TRAININGAXE = 2276, NC_RESEARCHFE = 2277, NC_AXEBOOMERANG = 2278, NC_POWERSWING = 2279, NC_AXETORNADO = 2280,
        NC_MAGMA_ERUPTION = 5006, NC_MAGMA_ERUPTION_DOTDAMAGE = 5015;
    private const int StMado = 12; // ST_MADO (skill.hpp:710)
    /// <summary>useskill_fail_cause USESKILL_FAIL_MADOGEAR (33), USESKILL_FAIL_NEED_EQUIPMENT (72), USESKILL_FAIL_MADOGEAR_RIDE (50).</summary>
    private const SkillFail FailMadogear = (SkillFail)33, FailMadogearRide = (SkillFail)50, FailToTarget = (SkillFail)11;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Ratio(NC_BOOSTKNUCKLE, (s, _, lv) => -100 + 260 * lv + s.Status.Dex, splash: false));
        add(new PileBunker());
        add(new Ratio(NC_VULCANARM, (s, _, lv) => -100 + 230 * lv + s.Status.Dex, splash: true));
        add(new FlameLauncher());
        add(new ColdSlower());
        add(new Ratio(NC_ARMSCANNON, (_, _, lv) => -100 + 400 + 350 * lv, splash: true));
        add(new StatusSkillImpl(NC_ACCELERATION));
        add(new StatusSkillImpl(NC_HOVERING));
        add(new SideSlide(NC_F_SIDESLIDE, front: true));
        add(new SideSlide(NC_B_SIDESLIDE, front: false));
        add(new SelfDestruction());
        add(new StatusSkillImpl(NC_SHAPESHIFT));
        add(new EmergencyCool());
        add(new InfraredScan());
        add(new Analyze());
        add(new MagneticField());
        add(new Barrier(NC_NEUTRALBARRIER, MechanicSc.NeutralBarrierMaster));
        add(new Barrier(NC_STEALTHFIELD, MechanicSc.StealthFieldMaster));
        add(new Repair());
        add(new AxeBoomerang());
        add(new PowerSwing());
        add(new AxeTornado());
        add(new FawSummon(NC_SILVERSNIPER));
        add(new FawSummon(NC_MAGICDECOY));
        add(new FawRemoval());
        add(new MagmaEruption());
        add(new MagmaEruptionDot());
    }

    // ---- NC_MAGMA_ERUPTION ----

    /// <summary>NC_MAGMA_ERUPTION: an area slam (+350 + 50 * lv, 90 % stun), then an eruption unit two attack motions later.</summary>
    public sealed class MagmaEruption() : WeaponSkillImpl(NC_MAGMA_ERUPTION)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, MechanicSc.Stun, 90, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 350 + 50 * lv;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Animation | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
            SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion * 2, 0, x, y, SkillId, lv, 0, flag);
        }
    }

    /// <summary>NC_MAGMA_ERUPTION_DOTDAMAGE: a misc hit of 800 + 200 * lv that may set the target burning.</summary>
    public sealed class MagmaEruptionDot() : SkillImpl(NC_MAGMA_ERUPTION_DOTDAMAGE)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart4(map, src, target, MechanicSc.Burning, 10 * lv, lv, 1000, src.Id, 0, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>skill_timerskill's positional case (skill.cpp:3941-3944): the eruption unit.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != NC_MAGMA_ERUPTION) return false;
        SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, skl.X, skl.Y, tick);
        return true;
    }

    /// <summary>skill_unit_onplace_timer UNT_MAGMA_ERUPTION (skill.cpp:7532-7538): two eruption hits each interval.</summary>
    public static bool MagmaOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId != NC_MAGMA_ERUPTION) return false;
        var data = map.Data!;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) <= 0 || !SkillUnits.Hit(map, g, bl, tick))
            return true;
        var type = SkillAttack.TypeOf(data.Skills.Get(NC_MAGMA_ERUPTION_DOTDAMAGE)!);
        SkillAttack.Attack(map, type, ss, ss, bl, NC_MAGMA_ERUPTION_DOTDAMAGE, g.SkillLv, tick, 0, u.Id);
        SkillAttack.Attack(map, type, ss, ss, bl, NC_MAGMA_ERUPTION_DOTDAMAGE, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    // skill_usave (the same-map warp of the two fields) is in Skills/SkillUsave.cs.

    public static bool IsMado(Unit u) => u is Player p && (p.Character.Option & UnitOption.OptionMadogear) != 0;

    private static void SelfAnimation(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick) =>
        UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, skillId, lv, DamageType.Single);

    /// <summary>A weapon skill (or a recursive splash) with a ratio formula and RE_LVL_DMOD(100).</summary>
    public sealed class Ratio(int skillId, Func<BattleUnit, BattleUnit, int, int> add, bool splash) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += add(src, target, lv);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        /// <summary>modifyDamageData (armcannon.cpp:14-19, boostknuckle.cpp:13-18, vulcanarm.cpp:13-18): two hits beside a
        /// Dual Cannon.</summary>
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (SkillId is NC_ARMSCANNON or NC_BOOSTKNUCKLE or NC_VULCANARM && src.Unit?.Sc.Has(MeisterSc.AbrDualCannon) == true) d.Div = 2;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!splash) SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
            else
            {
                if ((flag & 1) == 0 && SkillId == NC_ARMSCANNON) SkillAttack.AreaTemp[1] = 0; // armcannon.cpp splashSearch
                base.CastEndDamageId(map, src, target, lv, tick, flag);
            }
        }
    }

    public sealed class PileBunker() : WeaponSkillImpl(NC_PILEBUNKER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 200 + 100 * lv + src.Status.Str;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (map.Random.Next(100) >= 25 + 15 * lv) return;
            foreach (var t in new[] { MechanicSc.Kyrie, MechanicSc.Assumptio, MechanicSc.SteelBody, MechanicSc.GtChange, MechanicSc.GtRevitalize,
                         MechanicSc.AutoGuard, MechanicSc.ReflectDamage, MechanicSc.Defender, MechanicSc.Prestige, MechanicSc.Banding,
                         MechanicSc.MillenniumShield })
                StatusChange.End(map, target, t);
        }
    }

    /// <summary>NC_FLAMELAUNCHER: everything in the line to the target (skill_eightpath_algorithm).</summary>
    public sealed class FlameLauncher() : SkillImpl(NC_FLAMELAUNCHER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 200 + 300 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 150);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, MechanicSc.Burning, 20 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            SkillAttack.AreaTemp[1] = target.Id;
            SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, s.GetSplash(lv), s.GetMaxCount(lv), 0, src, SkillFlag.BctEnemy,
                t => SkillAttack.Attack(map, SkillAttack.TypeOf(s), src, src, t, SkillId, lv, tick, flag)); // skill_attack_area
        }
    }

    public sealed class ColdSlower() : SplashSkillImpl(NC_COLDSLOWER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 200 + 300 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 150);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            // first Frozen, and Freezing when that fails
            StatusChange.ScStart1(map, src, target, MechanicSc.Freeze, 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            if (!target.Sc.Has(MechanicSc.Freeze))
                StatusChange.ScStart1(map, src, target, MechanicSc.Freezing, 20 + 10 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>NC_F_SIDESLIDE / NC_B_SIDESLIDE: slide forward or back (skill_blown with BLOWN_IGNORE_NO_KNOCKBACK).</summary>
    public sealed class SideSlide(int skillId, bool front) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = (int)src.Dir;
            if (front) dir = (dir + 4) % 8;
            Knockback.Blown(map, src, target, map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv), dir, BlownFlag.IgnoreNoKnockback);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class SelfDestruction() : SplashSkillImpl(NC_SELFDESTRUCTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (IsMado(sd)) ScriptUnits.SetMadogear(sd, map.Data!, false, 0);
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f), skillUnits: true);
            sd.Character.Sp = 0; // status_set_sp(src, 0, 0)
            EnterSequence.Par(sd, Sp.Sp_, 0);
            SkillUnits.ClearOwner(map, src.Id); // skill_clear_unitgroup
        }
    }

    /// <summary>battle_calc_skill_base_damage for NC_SELFDESTRUCTION (battle.cpp:4100-4110): null for other skills.</summary>
    public static long? SelfDestructionDamage(BattleUnit src, int skillId, int lv)
    {
        if (skillId != NC_SELFDESTRUCTION) return null;
        var mainframe = src.Player is { } sd ? SkillTree.Check(sd, NC_MAINFRAME) : 0;
        var sp = src.Player?.Character.Sp ?? 0;
        long v = (long)(lv + 1) * (mainframe + 8) * (sp + src.Status.Vit);
        if (src.Level > 100) v = v * src.Level / 100;
        return v + (src.Unit is { } u ? Combat.Hp(u) : 0);
    }

    public sealed class EmergencyCool() : SkillImpl(NC_EMERGENCYCOOL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player sd) return;
            int[] limit = [-45, -75, -105];
            var i = 0;
            foreach (var eq in map.Data!.Skills.Get(SkillId)!.Require.EqItem)
            {
                if (sd.Inventory.Any(it => it.NameId == eq && it.Amount > 0)) break;
                i++;
            }
            Overheat(map, sd, limit[Math.Min(i, 2)]);
        }
    }

    public sealed class InfraredScan() : SkillImpl(NC_INFRAREDSCAN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                foreach (var t in new[] { MechanicSc.Hiding, MechanicSc.Cloaking, MechanicSc.CloakingExceed, MechanicSc.Camouflage, MechanicSc.NewMoon })
                    StatusChange.End(map, target, t);
                if (target.Sc.Get(MechanicSc.ShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10)
                    StatusChange.End(map, target, MechanicSc.ShadowForm);
                StatusChange.ScStart1(map, src, target, MechanicSc.InfraredScan, 10000, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            SelfAnimation(map, src, target, SkillId, lv, tick);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f), skillUnits: true, hidden: true);
        }
    }

    public sealed class Analyze() : SkillImpl(NC_ANALYZE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SelfAnimation(map, src, target, SkillId, lv, tick);
            StatusChange.ScStart1(map, src, target, MechanicSc.Analyze, 30 + 12 * lv, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    public sealed class MagneticField() : SkillImpl(NC_MAGNETICFIELD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart2(map, src, target, MechanicSc.MagneticField, 100, lv, src.Id, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            if (map.World is { } w && WoeBattle.FlagVs(w, map.Name)) // doesn't affect the caster in non-PvP maps
                StatusChange.ScStart2(map, src, target, MechanicSc.MagneticField, 100, lv, src.Id, UnitSkill.Time(map, SkillId, lv));
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
            SelfAnimation(map, src, target, SkillId, lv, tick);
        }
    }

    /// <summary>NC_NEUTRALBARRIER / NC_STEALTHFIELD: a field around the caster; cast again to take it down for free.</summary>
    public sealed class Barrier(int skillId, int master) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src.Sc.Has(master))
            {
                SkillUnits.ClearOwner(map, src.Id);
                _noConsume = true; // SKILL_NOCONSUME_REQ
                return;
            }
            SkillUnits.ClearOwner(map, src.Id); // cannot be used together with other ground skills
            if (SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick) is { } g)
                StatusChange.ScStart2(map, src, src, master, 100, lv, g.GroupId, UnitSkill.Time(map, SkillId, lv));
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    public sealed class Repair() : SkillImpl(NC_REPAIR)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (target is not Player dst || !IsMado(dst))
            {
                UnitSkill.Fail(sd, SkillId, FailToTarget);
                return;
            }
            var hp = lv switch { 1 => 4, 2 => 7, 3 => 13, 4 => 17, _ => 23 };
            var heal = dst.Character.MaxHp * hp / 100;
            SkillHelpers.Heal(map, target, heal, 0);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, heal != 0);
        }
    }

    public sealed class AxeBoomerang() : WeaponSkillImpl(NC_AXEBOOMERANG)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 150 + 50 * lv;
            if (src.Player is { } sd && sd.EquippedAt(EquipPos.HandR) is { } w && sd.Map?.Data?.Items.Get(w.NameId) is { Type: ItemType.Weapon } d)
                ratio += d.Weight / 10; // 10 weight in the database make 1 whole weight
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class PowerSwing() : WeaponSkillImpl(NC_POWERSWING)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + (src.Status.Str + src.Status.Dex) / 2 + 300 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Has(MeisterSc.AbrBattleWarior) == true) ratio *= 2; // powerswing.cpp:31-33
        }

        /// <summary>modifyDamageData (powerswing.cpp:13-18): div -2 beside a Battle Warrior.</summary>
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Sc.Has(MeisterSc.AbrBattleWarior) == true) d.Div = -2;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, MechanicSc.Stun, 10, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class AxeTornado() : SplashSkillImpl(NC_AXETORNADO)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 180 * lv + src.Status.Vit * 2;
            if (src.Unit?.Sc.Has(MechanicSc.AxeStomp) == true) ratio += 380;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
            if (SkillAttack.AreaTemp[2] == 0) SelfAnimation(map, src, src, SkillId, lv, tick);
        }
    }

    // ---- Mado Gear ----

    /// <summary>
    /// skill_check_condition_castbegin's Mado Gear rules: on a Mado Gear only AllowOnMado skills (skill.cpp:8331-8337),
    /// ST_MADO needs one (9108-9113). False = fail (the message is sent).
    /// </summary>
    public static bool CheckCastBegin(Player p, SkillData s)
    {
        var mado = IsMado(p);
        if (mado && !s.Inf2.Contains("AllowOnMado"))
        {
            UnitSkill.Fail(p, s.Id, FailMadogearRide);
            return false;
        }
        if (s.Require.State == StMado && !mado)
        {
            UnitSkill.Fail(p, s.Id, FailMadogear);
            return false;
        }
        return true;
    }

    /// <summary>skill_get_requirement (skill.cpp:9864-9867): Shape Shift and Repair also need the ItemCost entry after the levels.</summary>
    public static (int, int)? LastItemCost(SkillData s)
    {
        if (s.Id is not (NC_SHAPESHIFT or NC_REPAIR) || s.MaxLevel >= s.Require.ItemId.Length) return null;
        var id = s.Require.ItemId[s.MaxLevel];
        return id != 0 ? (id, s.Require.Amount[s.MaxLevel]) : null;
    }

    private const int MsiFailNeedEquippedPropertySaintBullet = 2558; // clif.hpp MSI_FAIL_NEED_EQUIPPED_PROPERTY_SAINT_BULLET

    /// <summary>
    /// skill_check_condition_castbegin's Equipment check (skill.cpp:9165-9215): the NC_ devices only need to be carried (one of
    /// them), Pile Bunker needs one of its pile bunkers worn (Platinum Alter one of its bullets), other skills every listed item worn.
    /// </summary>
    public static bool CheckEquipment(Player p, SkillData s)
    {
        var eq = s.Require.EqItem;
        if (eq.Count == 0) return true;
        var count = eq.Count;
        foreach (var id in eq)
        {
            switch (s.Id)
            {
                case NC_PILEBUNKER:
                    if (!p.Inventory.Any(i => i.NameId == id && i.Equip != 0))
                    {
                        if (--count == 0) { UnitSkill.Fail(p, s.Id, SkillFail.ThisWeapon); return false; }
                        continue;
                    }
                    break;
                case RebellionSkills.RL_P_ALTER: // one of the three bullets worn (skill.cpp:9176-9189)
                    if (!p.Inventory.Any(i => i.NameId == id && i.Equip != 0))
                    {
                        if (--count == 0) { p.Send(new RoServer.Protocol.ZcMsg { MsgId = MsiFailNeedEquippedPropertySaintBullet }); return false; }
                        continue;
                    }
                    break;
                case NC_ACCELERATION or NC_SELFDESTRUCTION or NC_SHAPESHIFT or NC_EMERGENCYCOOL or NC_MAGNETICFIELD or NC_NEUTRALBARRIER
                    or NC_STEALTHFIELD:
                    if (!p.Inventory.Any(i => i.NameId == id && i.Amount > 0))
                    {
                        if (--count == 0) { UnitSkill.Fail(p, s.Id, SkillFail.NeedEquipment, 0, eq[0]); return false; }
                        continue;
                    }
                    break;
                default:
                    if (!p.Inventory.Any(i => i.NameId == id && i.Equip != 0)) { UnitSkill.Fail(p, s.Id, SkillFail.NeedEquipment, 0, id); return false; }
                    break;
            }
        }
        return true;
    }

    /// <summary>pc_overheat: heat up (or cool down) the Mado Gear.</summary>
    public static void Overheat(MapInstance map, Player sd, int heat)
    {
        if (sd.Sc.Get(MechanicSc.OverheatLimitPoint) is { } sce)
        {
            sce.Val1 = Math.Clamp(sce.Val1 + heat, 0, 1000);
            if (heat < 0 && sce.Val1 == 0) // cooling device used
            {
                StatusChange.End(map, sd, MechanicSc.OverheatLimitPoint);
                StatusChange.End(map, sd, MechanicSc.Overheat);
            }
        }
        else if (heat > 0)
            StatusChange.ScStart1(map, sd, sd, MechanicSc.OverheatLimitPoint, 100, heat, 1000);
    }

    /// <summary>battle_calc_damage (battle.cpp:2033-2035): a hit dealt from a Mado Gear heats it, by 3 with a fire weapon.</summary>
    public static void HeatOnDamage(Unit? target, int element)
    {
        if (target is Player sd && sd.Map is { } map && IsMado(sd)) Overheat(map, sd, element == EleFire ? 3 : 1);
    }

    /// <summary>status_calc_speed on a Mado Gear (status.cpp:8028-8039): other statuses do not change it. 0 off the Mado.</summary>
    public static int MadoSpeed(Player p, int speed)
    {
        if (!IsMado(p)) return 0;
        var licence = SkillTree.Check(p, NC_MADOLICENCE);
        var val = licence < 5 ? 50 - 10 * licence : -25;
        if (p.Sc.Has(MechanicSc.Acceleration)) val -= 25;
        speed += speed * val / 100;
        return Math.Clamp(speed, 20, 1000);
    }

    /// <summary>The player part of status_calc_pc: Mado weight (3688-3689) and NC_MAINFRAME DEF (4583-4584).</summary>
    public static void CalcPlayer(Player p, StatusData s, bool weight)
    {
        // status_calc_pc (status.cpp:4500-4503): NC_TRAININGAXE HIT with an axe (3 a level) or a mace (2 a level)
        if (!weight && SkillTree.Check(p, NC_TRAININGAXE) is var ta and > 0)
            s.Hit += s.Weapon is W1hAxe or W2hAxe ? ta * 3 : s.Weapon is WMace or W2hMace ? ta * 2 : 0;
        if (!IsMado(p)) return;
        if (weight) s.MaxWeight += 15000;
        else if (SkillTree.Check(p, NC_MAINFRAME) is var mf and > 0) s.Def += 20 + mf * 20;
    }

    /// <summary>battle_addmastery (battle.cpp:2297-2298, 2300, 2363-2371): NC_RESEARCHFE on fire / earth targets, NC_MADOLICENCE,
    /// NC_TRAININGAXE on axes and maces.</summary>
    public static long Mastery(Func<int, int> check, int targetDefEle, int weapon)
    {
        long damage = 0;
        if (check(NC_RESEARCHFE) is var fe and > 0 && targetDefEle is EleFire or EleEarth) damage += fe * 10;
        damage += 15 * check(NC_MADOLICENCE); // granted even without the Mado Gear
        if (check(NC_TRAININGAXE) is var ta and > 0)
            damage += weapon is W1hAxe or W2hAxe ? ta * 5 : weapon is WMace or W2hMace ? ta * 4 : 0;
        return damage;
    }

    /// <summary>The Arm Cannon element: the cannonball's (armcannon.cpp modifyElement). -1 = no change.</summary>
    public static int Element(BattleUnit src, int skillId) =>
        skillId == NC_ARMSCANNON && src.Player is { } sd && sd.SkillState.ArrowAtk && StatusCalcPort.BonusOf(sd).ArrowEle is var e and > 0 ? e : -1;

    // ---- status calc ----

    /// <summary>The Mechanic statuses on DEF, soft DEF, MDEF, soft MDEF and FLEE.</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(MechanicSc.Analyze) is { } an)
        {
            var r = 14 * an.Val1;
            s.Def -= s.Def * r / 100;
            s.Def2 -= s.Def2 * r / 100;
            s.Mdef -= s.Mdef * r / 100;
            s.Mdef2 -= s.Mdef2 * r / 100;
        }
        if (sc.Get(MechanicSc.NeutralBarrier) is { } nb)
        {
            s.Def += s.Def * nb.Val2 / 100;
            s.Mdef += s.Mdef * nb.Val2 / 100;
        }
        if (sc.Has(MechanicSc.InfraredScan)) s.Flee -= s.Flee * 30 / 100;
    }

    /// <summary>status_calc_speed's slow values of the Mechanic statuses.</summary>
    public static int Slow(StatusChanges sc) => sc.Has(MechanicSc.StealthField) ? 20 : sc.Has(MechanicSc.Hovering) ? 10 : 0;

    /// <summary>SC_MAGNETICFIELD's move lock (status.cpp:5616-5619): everyone but the caster.</summary>
    public static bool BlocksMove(Unit u) => u.Sc.Get(MechanicSc.MagneticField) is { } m && m.Val2 != u.Id;

    /// <summary>is_attack_hitting (battle.cpp:3255-3256): ranged weapon hits miss a unit in a Neutral Barrier.</summary>
    public static bool BarrierMisses(Unit? target, int flag) =>
        target?.Sc.Has(MechanicSc.NeutralBarrier) == true && (flag & (0x40 /* BF_LONG */ | 0x02 /* BF_MAGIC */)) == 0x40;

    // ---- FAW (Silver Sniper, Magic Decoy) ----

    public const int NC_SILVERSNIPER = 2281, NC_MAGICDECOY = 2282, NC_DISJOINT = 2283;
    public const int MobIdSilverSniper = 2042, MobIdMagicDecoyFire = 2043, MobIdMagicDecoyWater = 2044,
        MobIdMagicDecoyEarth = 2045, MobIdMagicDecoyWind = 2046; // mob.hpp:72-76
    private const int ItemScarletPts = 6360, ItemIndigoPts = 6361, ItemYellowWishPts = 6362, ItemLimeGreenPts = 6363; // itemdb.hpp:148-151

    /// <summary>NC_SILVERSNIPER (fawsilversniper.cpp) summons the sniper where it was cast; NC_MAGICDECOY (fawmagicdecoy.cpp)
    /// opens the element stone list (clif_magicdecoy_list) and summons the decoy of the stone picked (MagicDecoy).
    /// Both check the summon limit first (skill_check_condition_castend 9418-9436).</summary>
    public sealed class FawSummon(int skillId) : SkillImpl(skillId)
    {
        public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv)
        {
            var bc = map.Data!.Battle;
            var maxcount = map.Data.Skills.Get(SkillId)?.GetMaxCount(lv) ?? 0;
            if ((bc.Get("land_skill_limit", 0xFFF) & 0x1) == 0 || maxcount <= 0) return true;
            var c = map.Units.OfType<Mob>().Count(md => md.MasterId == p.Id && md.SpecialAi == MobAiType.Faw
                && (SkillId == NC_MAGICDECOY ? md.Data.Id is >= MobIdMagicDecoyFire and <= MobIdMagicDecoyWind : md.Data.Id == MobIdSilverSniper));
            if (c < maxcount) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillId == NC_SILVERSNIPER)
            {
                MobSummons.Summon(map, src, x, y, MobIdSilverSniper, MobAiType.Faw, UnitSkill.Time(map, SkillId, lv), SkillId, lv);
                return;
            }
            if (src is not Player sd) return;
            // clif_magicdecoy_list (clif.cpp:19723-19753): the IG_ELEMENT stones in the inventory
            var data = map.Data!;
            var group = data.ItemGroups.Id("ELEMENT") is { } gid ? data.ItemGroups.Get(gid) : null;
            var pkt = new RoServer.Protocol.ZcMakingarrowList();
            foreach (var it in sd.Inventory)
                if (group is not null && group.SubGroups.Values.Any(sg => sg.Data.Values.Any(e => e.NameId == it.NameId))
                    && pkt.Items.All(i => i.ItemId != (uint)it.NameId))
                    pkt.Items.Add(new RoServer.Protocol.ZcMakingarrowListSub { ItemId = (uint)it.NameId });
            if (pkt.Items.Count == 0) { UnitSkill.Fail(sd, NC_MAGICDECOY); return; }
            sd.Send(pkt);
            sd.SkillState.MenuSkillId = NC_MAGICDECOY;
            sd.SkillState.MenuSkillVal = lv;
            sd.SkillState.MenuSkillVal2 = (x << 16) | (y & 0xFFFF); // sc.comet_x / comet_y
        }
    }

    /// <summary>skill_magicdecoy (skill.cpp:13643-13685): the stone picked from the list decides the decoy's element.</summary>
    // Ported from rathena src/map/skill.cpp:13643-13685 (commit 1c33058), GPL-3.0
    public static void MagicDecoy(MapInstance map, Player sd, int itemId)
    {
        var st = sd.SkillState;
        var lv = st.MenuSkillVal;
        int x = st.MenuSkillVal2 >> 16, y = st.MenuSkillVal2 & 0xFFFF;
        st.MenuSkillVal = st.MenuSkillVal2 = 0;
        var data = map.Data!;
        var group = data.ItemGroups.Id("ELEMENT") is { } gid ? data.ItemGroups.Get(gid) : null;
        var mobId = itemId switch
        {
            ItemScarletPts => MobIdMagicDecoyFire,
            ItemIndigoPts => MobIdMagicDecoyWater,
            ItemYellowWishPts => MobIdMagicDecoyWind,
            ItemLimeGreenPts => MobIdMagicDecoyEarth,
            _ => 0,
        };
        var inGroup = group is not null && group.SubGroups.Values.Any(sg => sg.Data.Values.Any(e => e.NameId == itemId));
        var it = sd.Inventory.FirstOrDefault(i => i.NameId == itemId && i.Equip == 0);
        if (itemId == 0 || !inGroup || it is null || lv == 0 || mobId == 0 || !Items.InventoryOps.Delete(sd, data, it.Index, 1))
        {
            UnitSkill.Fail(sd, NC_MAGICDECOY);
            return;
        }
        MobSummons.Summon(map, sd, x, y, mobId, MobAiType.Faw, UnitSkill.Time(map, NC_MAGICDECOY, lv), NC_MAGICDECOY, lv);
    }

    /// <summary>NC_DISJOINT (fawremoval.cpp): kills a Silver Sniper or Magic Decoy.</summary>
    public sealed class FawRemoval() : SkillImpl(NC_DISJOINT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Mob md) return;
            if (md.Data.Id is >= MobIdSilverSniper and <= MobIdMagicDecoyWind) Combat.StatusDamage(map, src, md, md.Hp, 0); // status_kill
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>status_calc_mob_ flag 16 for the FAW summons (status.cpp:2952-2973).</summary>
    public static void FawStatus(Mob md, Unit master, int skillId, int skillLv)
    {
        var st = md.Status;
        var ms = Combat.StatusOf(master);
        var level = master switch { Player p => p.Character.BaseLevel, Mob m => m.Level, _ => 1 };
        if (skillId == NC_SILVERSNIPER)
        {
            st.MaxHp = 1000 * skillLv + Combat.Hp(master) / 3 + level * 12;
            st.Batk = 200 * skillLv;
        }
        else if (skillId == NC_MAGICDECOY)
        {
            var sp = master is Player mp ? mp.Character.Sp : 0;
            st.MaxHp = 1000 * skillLv + sp * 4 + level * 12;
            st.MatkMin = st.MatkMax = 250 + 50 * skillLv;
        }
    }

    // ---- status hooks ----

    /// <summary>The hidden part of SC_STEALTHFIELD: status_check_visibility (status.cpp:2327 players, 2340 others) hides the
    /// unit from anything that is not a boss and not a detector (a player with bPerfectHide also from detectors);
    /// status_check_skilluse (2252) does the same for single-target skills (skillTargeted), where detectors see it.</summary>
    public static bool StealthHides(Unit src, Unit target, bool skillTargeted)
    {
        if (src == target || target.Sc.Empty || !target.Sc.Has(MechanicSc.StealthField)) return false;
        var mode = src is Mob m ? m.Mode : 0;
        var isBoss = src is Mob { Data.Class: MobClass.Boss };
        var isDetector = (mode & MobMode.Detector) != 0;
        if (isBoss) return false;
        if (skillTargeted) return !isDetector;
        return target is Player tp ? tp.Status?.Bonus.PerfectHiding == true || !isDetector : !isDetector;
    }

    /// <summary>status_calc_element / status_calc_element_lv (status.cpp:8790-8791, 8818-8819): SC_SHAPESHIFT gives its
    /// element at level 1; -1 = none.</summary>
    public static int ShapeShiftElement(StatusChanges sc) => !sc.Empty && sc.Get(MechanicSc.ShapeShift) is { } e ? e.Val2 : -1;

    /// <summary>status_change_start's val setup for the Mechanic statuses.</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case MechanicSc.ShapeShift: // status.cpp:11926-11933: the element of the level
                val2 = val1 switch { 1 => 3 /* ELE_FIRE */, 2 => 2 /* ELE_EARTH */, 3 => 4 /* ELE_WIND */, 4 => 1 /* ELE_WATER */, _ => val2 };
                break;
            case MechanicSc.MagneticField: // status.cpp:12166-12169
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case MechanicSc.Overheat or MechanicSc.OverheatLimitPoint or MechanicSc.StealthField: // status.cpp:12528-12533
                tickTime = (int)Math.Min(tick, int.MaxValue);
                tick = StatusChange.Infinite;
                break;
            case MechanicSc.StealthFieldMaster: // status.cpp:12534-12537
                tickTime = val3 = 2000 + 1000 * val1;
                val4 = (int)(tick / tickTime);
                break;
            case MechanicSc.NeutralBarrier: // status.cpp:12554-12557
                val2 = 10 + val1 * 5; // DEF / MDEF
                tick = StatusChange.Infinite;
                break;
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case MechanicSc.OverheatLimitPoint: // status.cpp:14766-14782
                if (--e.Val1 >= 0) // cooling
                {
                    if (e.Val2 == 0)
                    {
                        int[] limit = [150, 200, 280, 360, 450];
                        var lv = bl is Player sd ? Math.Clamp(SkillTree.Check(sd, NC_MAINFRAME), 0, limit.Length - 1) : 0;
                        if (e.Val1 > limit[lv]) e.Val2 = 1; // flag the limit once it has been met
                    }
                    else
                    {
                        StatusChange.End(map, bl, MechanicSc.Overheat);
                        if (e.Val2 > 0) StatusChange.ScStart1(map, bl, bl, MechanicSc.Overheat, 100, e.Val1, 975);
                    }
                    return 1000;
                }
                return 0;
            case MechanicSc.Overheat: // status.cpp:14784-14794: 1 % HP a second, never below 1
            {
                var damage = Combat.MaxHp(bl) / 100;
                if (damage >= Combat.Hp(bl)) damage = Combat.Hp(bl) - 1;
                if (damage > 0) Combat.StatusDamage(map, null, bl, damage, 0);
                return 975;
            }
            case MechanicSc.MagneticField: // status.cpp:14796-14808
                if (--e.Val4 >= 0)
                {
                    if (map.Find(e.Val2) is not { IsDead: false } src || src.Map != map) return 0;
                    if (!StatusChange.Charge(map, bl, 0, 50) && bl is Player p) StatusChange.Charge(map, bl, 0, p.Character.Sp); // status_zap
                    return bl.Sc.Has(e.Type) ? 1000 : 0;
                }
                return 0;
            case MechanicSc.StealthField: // no timer case in rathena: it ends after its interval
                return 0;
            case MechanicSc.StealthFieldMaster: // status.cpp:14989-14996
                if (--e.Val4 >= 0)
                {
                    if (!StatusChange.Charge(map, bl, 0, Combat.StatusOf(bl).MaxSp * 3 / 100)) return 0;
                    return e.Val3;
                }
                return 0;
        }
        return null;
    }

    /// <summary>status_change_end (status.cpp:13856-13864): the master status takes its field down.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type is MechanicSc.NeutralBarrierMaster or MechanicSc.StealthFieldMaster && e.Val2 != 0 && SkillUnits.Group(map, e.Val2) is { } g)
            SkillUnits.DelGroup(map, g);
    }

    // ---- the barrier units ----

    /// <summary>skill_unit_onplace for UNT_NEUTRALBARRIER / UNT_STEALTHFIELD (skill.cpp:6661-6671). True = handled.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        switch (g.SkillId)
        {
            case NC_STEALTHFIELD:
                if (bl.Id != g.SrcId && !bl.Sc.Has(MechanicSc.StealthField)) // doesn't work on self
                    StatusChange.ScStart1(map, ss, bl, MechanicSc.StealthField, 100, g.SkillLv, g.Limit);
                return true;
            case NC_NEUTRALBARRIER:
                if (!bl.Sc.Has(MechanicSc.NeutralBarrier))
                    StatusChange.Start(map, ss, bl, MechanicSc.NeutralBarrier, 10000, g.SkillLv, 0, 0, 0, g.Limit, ScStart.NoIcon);
                return true;
        }
        return false;
    }

    /// <summary>skill_unit_onleft (skill.cpp:7743-7745): off the field, the status ends.</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        foreach (var (skill, type) in new[] { (NC_NEUTRALBARRIER, MechanicSc.NeutralBarrier), (NC_STEALTHFIELD, MechanicSc.StealthField) })
            if (bl.Sc.Has(type) && !SkillUnits.Groups(map).Any(g => g.SkillId == skill && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
                StatusChange.End(map, bl, type);
    }

    /// <summary>skill_delunitgroup (skill.cpp:12038-12062): the caster's master status ends with the field.</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId is not (NC_NEUTRALBARRIER or NC_STEALTHFIELD) || map.Find(g.SrcId) is not { } src) return;
        var master = g.SkillId == NC_NEUTRALBARRIER ? MechanicSc.NeutralBarrierMaster : MechanicSc.StealthFieldMaster;
        if (src.Sc.Get(master) is { } m)
        {
            m.Val2 = 0;
            StatusChange.End(map, src, master);
        }
        if (g.SkillId == NC_NEUTRALBARRIER) StatusChange.End(map, src, MechanicSc.NeutralBarrier);
    }

    /// <summary>skill_unit_onplace (skill.cpp:6398-6399, 6747-6748): IgnoreHovering ground skills skip a hovering unit.</summary>
    public static bool HoverSkips(Unit bl, SkillData sk) => bl.Sc.Has(MechanicSc.Hovering) && sk.Inf2.Contains("IgnoreHovering");
}
