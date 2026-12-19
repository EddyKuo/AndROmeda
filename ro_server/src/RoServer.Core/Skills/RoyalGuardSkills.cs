// Royal Guard skills. Ported from rathena src/map/skills/swordman/banishingpoint.cpp, shieldpress.cpp, pinpointattack.cpp,
// forceofvanguard.cpp, rageburst.cpp, shieldspell.cpp, overbrand.cpp, moonslasher.cpp, rayofgenesis.cpp, piety.cpp,
// earthdrive.cpp, hesperuslit.cpp, cannonspear.cpp, banding.cpp and skill_factory_swordman.cpp:190-229 (LG_EXEEDBREAK,
// LG_INSPIRATION, LG_PRESTIGE are StatusSkillImpl, LG_REFLECTDAMAGE a toggled StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   skill.cpp: LG_PRESTIGE / LG_RAGEBURST castbegin 8826-8840, LG_RAGEBURST requirement 10018-10019 (every rage
//   counter), skill_banding_count 11187-11192 and party.cpp party_foreachsamemap 1414-1450, UNT_BANDING 7451-7453 and
//   12334-12345 (kept while SC_BANDING runs), LG_BANDING group end 12029-12035, LG_SHIELDPRESS packet 3027-3028;
//   status.cpp: start values 12124-12175 (SC_REFLECTDAMAGE, SC_FORCEOFVANGUARD, SC_EXEEDBREAK, SC_PRESTIGE,
//   SC_SHIELDSPELL_*, SC_BANDING, SC_INSPIRATION), timers 14743-14762 / 14811-14834, SC_BANDING end 13757-13765,
//   intervals 9597-9600, SC_FORCEOFVANGUARD / SC_INSPIRATION max HP 3216-3219, SC_INSPIRATION stats 6793-7138 / HIT
//   7557-7558, WATK 7373-7376, MATK 7460-7463, SC_PRESTIGE / SC_BANDING DEF 7816-7819;
//   battle.cpp: SC_PRESTIGE magic evasion 1617-1620, SC_FORCEOFVANGUARD rage counters 1937-1938 and DEF 4759-4763,
//   LG_PINPOINTATTACK always critical 3022, SC_EXEEDBREAK 4666-4669 and 7346-7347, LG_SHIELDPRESS damage 5667-5675.
// Coverage: LG_CANNONSPEAR, LG_BANISHINGPOINT, LG_SHIELDPRESS, LG_REFLECTDAMAGE (the status), LG_PINPOINTATTACK,
// LG_FORCEOFVANGUARD, LG_RAGEBURST, LG_SHIELDSPELL, LG_EXEEDBREAK, LG_OVERBRAND, LG_PRESTIGE, LG_BANDING, LG_MOONSLASHER,
// LG_RAYOFGENESIS, LG_PIETY, LG_EARTHDRIVE, LG_HESPERUSLIT, LG_INSPIRATION, LG_TRAMPLE (swordman/trample.cpp).
// LG_KINGS_GRACE: kingsgrace.cpp, skill_unit_onplace 6650-6658 / onleft 7742-7749, status.cpp:12466-12470 / 14965-14970,
// battle.cpp:1481 (damage blocked), and battle_check_target's rule (battle.cpp:8010): a player under it is no enemy of
// anything whose master is not a player (KingsGraceShields, called from Combat.IsEnemy).
// Also ported: SC_REFLECTDAMAGE in battle_calc_return_damage (battle.cpp:5366-5367 area reflection through
// battle_damage_area 7055-7081, 6893-6894 the attacker's reduction; Battle/StatusDamage.Reflect), walking while casting
// Exceed Break (unit.cpp:1813, 2565 and its speed status.cpp:8040-8044; SageSkills.CastBlocksWalk / CastSpeedRate),
// LG_TRAMPLE's trap splash (skill_destroy_trap, SkillUnits.DestroyTrapSplash), Earth Drive removing ground units
// (skill_cell_overlap 11240-11248, SkillUnits.RemoveUnitsInArea), Hesperus Lit's rage counters (applyCounterAdditionalEffects,
// run here from ApplyAdditionalEffects).
// The 4th job SC_SPEAR_SCAR / SC_SHIELD_POWER bonuses: cannonspear.cpp:29-31, banishingpoint.cpp:24-26, shieldpress.cpp:23-25,
// earthdrive.cpp:34-36.
// Left out: the Ray of Genesis / Banding partner checks, the
// area reflection of Death Bound damage under Reflect Damage (Death Bound is in RuneKnightSkills).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>The Royal Guard sc_type values (status.hpp).</summary>
public static class RoyalGuardSc
{
    public const int Blind = 8, Bleeding = 9, ReflectDamage = 376, ForceOfVanguard = 377, ShieldSpellHp = 378, ShieldSpellSp = 379,
        ShieldSpellAtk = 380, ExeedBreak = 381, Prestige = 382, Banding = 383, BandingDefence = 384, EarthDrive = 385,
        Inspiration = 386, OverbrandReady = 751, KingsGrace = 562;
}

public static class RoyalGuardSkills
{
    public const int LG_CANNONSPEAR = 2307, LG_BANISHINGPOINT = 2308, LG_TRAMPLE = 2309, LG_SHIELDPRESS = 2310, LG_REFLECTDAMAGE = 2311,
        LG_PINPOINTATTACK = 2312, LG_FORCEOFVANGUARD = 2313, LG_RAGEBURST = 2314, LG_SHIELDSPELL = 2315, LG_EXEEDBREAK = 2316,
        LG_OVERBRAND = 2317, LG_PRESTIGE = 2318, LG_BANDING = 2319, LG_MOONSLASHER = 2320, LG_RAYOFGENESIS = 2321, LG_PIETY = 2322,
        LG_EARTHDRIVE = 2323, LG_HESPERUSLIT = 2324, LG_INSPIRATION = 2325, LG_KINGS_GRACE = 5013;
    private const int SM_BASH = 5, CR_SPEARQUICKEN = 258, CR_DEFENDER = 257;
    private const int EqpWeapon = EquipBreak.EqpWeapon, EqpShield = EquipBreak.EqpShield, EqpArmor = EquipBreak.EqpArmor,
        EqpHelm = EquipBreak.EqpHelm;

    public static void Register(Action<SkillImpl> add)
    {
        add(new MageSkills.GroundUnit(LG_KINGS_GRACE)); // kingsgrace.cpp: skill_unitsetting
        add(new CannonSpear());
        add(new BanishingPoint());
        add(new ShieldPress());
        add(new StatusSkillImpl(LG_REFLECTDAMAGE, endIfRunning: true));
        add(new PinpointAttack());
        add(new ForceOfVanguard());
        add(new RageBurst());
        add(new ShieldSpell());
        add(new StatusSkillImpl(LG_EXEEDBREAK));
        add(new OverBrand());
        add(new StatusSkillImpl(LG_PRESTIGE));
        add(new Banding());
        add(new MoonSlasher());
        add(new RayOfGenesis());
        add(new Piety());
        add(new EarthDrive());
        add(new HesperusLit());
        add(new StatusSkillImpl(LG_INSPIRATION));
        add(new Trample());
    }

    /// <summary>LG_TRAMPLE (trample.cpp): 25 + 25 * lv % to destroy the traps around; they are not given back.</summary>
    public sealed class Trample() : SkillImpl(LG_TRAMPLE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            Animation(map, src, target, SkillId, lv, tick);
            if (map.Random.Next(100) >= 25 + 25 * lv) return;
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var g in SkillUnits.Groups(map).ToList())
            {
                if (map.Data.Skills.Get(g.SkillId)?.Inf2.Contains("IsTrap") != true) continue;
                foreach (var u in g.Units.Where(u => u.Alive && Math.Abs(u.X - target.X) <= range && Math.Abs(u.Y - target.Y) <= range).ToList())
                {
                    SkillUnits.DestroyTrapSplash(map, g, u, tick); // skill_destroy_trap: Claymore, Land Mine, ... go off first
                    if (u.Alive) SkillUnits.DelUnit(map, g, u);
                }
            }
        }
    }

    private static void Animation(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick) =>
        UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, skillId, lv, DamageType.Single);

    /// <summary>The worn shield (equip_index[EQI_HAND_L] holding an IT_ARMOR).</summary>
    private static (Items.InventoryItem Item, ItemData Data)? Shield(Player sd)
    {
        if (sd.EquippedAt(EquipPos.HandL) is { } it && sd.Map?.Data?.Items.Get(it.NameId) is { Type: ItemType.Armor } d) return (it, d);
        return null;
    }

    public sealed class CannonSpear() : SplashSkillImpl(LG_CANNONSPEAR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + lv * (120 + src.Status.Str);
            if (src.Unit?.Sc.Has(ImperialGuardSc.SpearScar) == true) ratio += 400; // cannonspear.cpp:29-31
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
            if (SkillAttack.AreaTemp[2] == 0) Animation(map, src, src, SkillId, lv, tick);
        }
    }

    public sealed class BanishingPoint() : WeaponSkillImpl(LG_BANISHINGPOINT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv;
            if (src.Player is { } sd) ratio += SkillTree.Check(sd, SM_BASH) * 70;
            if (src.Unit?.Sc.Has(ImperialGuardSc.SpearScar) == true) ratio += 800; // banishingpoint.cpp:24-26
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += 5 * lv;
    }

    public sealed class ShieldPress() : WeaponSkillImpl(LG_SHIELDPRESS)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv;
            if (src.Player is { } sd)
            {
                ratio += sd.Character.Str; // only the base STR, without the job bonus
                if (sd.Sc.Has(ImperialGuardSc.ShieldPower)) ratio += lv * 15 * SkillTree.Check(sd, ImperialGuardSkills.IG_SHIELD_MASTERY); // shieldpress.cpp:23-25
                if (Shield(sd) is { } sh) ratio += sh.Data.Weight / 10;
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>The weapon damage added after the critical bonus (battle.cpp:5667-5675): Shield Press adds VIT * shield refine.</summary>
    public static long AfterCritAdd(BattleUnit src, int skillId) =>
        skillId == LG_SHIELDPRESS && src.Player is { } sd && Shield(sd) is { } sh ? (long)src.Status.Vit * sh.Item.Refine : 0;

    public sealed class PinpointAttack() : WeaponSkillImpl(LG_PINPOINTATTACK)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (Knockback.MovePos(map, src, target.X, target.Y, true, true)) Knockback.Blown(map, src); // skill_check_unit_movepos(5, ...)
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv + 5 * src.Status.Agi;
            RangerSkills.LvlDmod(src, ref ratio, 120);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var known = src is Player sd ? SkillTree.Check(sd, SkillId) : lv;
            var st = Combat.StatusOf(src);
            var rate = 30 + 5 * known + (st.Agi + Combat.Side(src).Level) / 10;
            switch (lv)
            {
                case 1:
                    StatusChange.ScStart2(map, src, target, RoyalGuardSc.Bleeding, rate, lv, src.Id, UnitSkill.Time(map, SkillId, lv));
                    break;
                case 2: EquipBreak.Break(map, src, target, EqpHelm, rate * 100, SkillFlag.BctEnemy); break;
                case 3: EquipBreak.Break(map, src, target, EqpShield, rate * 100, SkillFlag.BctEnemy); break;
                case 4: EquipBreak.Break(map, src, target, EqpArmor, rate * 100, SkillFlag.BctEnemy); break;
                case 5: EquipBreak.Break(map, src, target, EqpWeapon, rate * 100, SkillFlag.BctEnemy); break;
            }
        }
    }

    /// <summary>is_attack_critical (battle.cpp:3022): Pinpoint Attack always crits.</summary>
    public static bool AlwaysCritical(int skillId) => skillId == LG_PINPOINTATTACK;

    /// <summary>LG_FORCEOFVANGUARD: a toggle; turning it off takes no requirement.</summary>
    public sealed class ForceOfVanguard() : SkillImpl(LG_FORCEOFVANGUARD)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target.Sc.Has(RoyalGuardSc.ForceOfVanguard))
            {
                var ended = StatusChange.End(map, target, RoyalGuardSc.ForceOfVanguard);
                if (ended) UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
                else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            if (StatusChange.ScStart1(map, src, target, RoyalGuardSc.ForceOfVanguard, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, SkillFail.Level);
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    public sealed class RageBurst() : WeaponSkillImpl(LG_RAGEBURST)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var lost = src.Unit is { } u ? Combat.MaxHp(u) - Combat.Hp(u) : 0;
            if (src.Player is { SkillState.SpiritBallOld: > 0 } sd) ratio += -100 + 200 * sd.SkillState.SpiritBallOld + lost / 100;
            else ratio += 2900 + lost;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.SkillState.SpiritBall == 0) // skill.cpp:8834-8840
            {
                UnitSkill.Fail(p, SkillId, SkillFail.SkillInterval);
                return false;
            }
            p.SkillState.SpiritBallOld = p.SkillState.SpiritBall;
            return true;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // skill_get_requirement (skill.cpp:10018-10019): every rage counter is used, at least one
            if (src is Player sd && (flag & 1) == 0) SpiritBalls.Del(map, sd, Math.Max(1, sd.SkillState.SpiritBall));
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    public sealed class ShieldSpell() : SkillImpl(LG_SHIELDSPELL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = lv == 1 ? RoyalGuardSc.ShieldSpellHp : lv == 2 ? RoyalGuardSc.ShieldSpellSp : RoyalGuardSc.ShieldSpellAtk;
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class OverBrand() : SplashSkillImpl(LG_OVERBRAND)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += src.Unit?.Sc.Has(RoyalGuardSc.OverbrandReady) == true ? -100 + 500 * lv : -100 + 350 * lv;
            if (src.Player is { } sd) ratio += SkillTree.Check(sd, CR_SPEARQUICKEN) * 50;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class MoonSlasher() : SplashSkillImpl(LG_MOONSLASHER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) Animation(map, src, target, SkillId, lv, tick); // splashSearch
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 120 * lv + (src.Player is { } sd ? SkillTree.Check(sd, LG_OVERBRAND) * 80 : 0);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, src, RoyalGuardSc.OverbrandReady, 100, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class RayOfGenesis() : SplashSkillImpl(LG_RAYOFGENESIS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 350 * lv + src.Status.Int * 3;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var ts = Combat.StatusOf(target);
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon) // 50 % blind on undead and demons
                StatusChange.ScStart1(map, src, target, RoyalGuardSc.Blind, 50, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>modifyElement: Ray of Genesis is neutral under Inspiration, Hesperus Lit holy with 5+ in Banding. -1 = no change.</summary>
    public static int Element(Unit? src, int skillId) => skillId switch
    {
        LG_RAYOFGENESIS when src?.Sc.Has(RoyalGuardSc.Inspiration) == true => EleNeutral,
        LG_HESPERUSLIT when src?.Sc.Get(RoyalGuardSc.Banding) is { Val2: > 4 } => EleHoly,
        _ => -1,
    };

    public sealed class Piety() : SkillImpl(LG_PIETY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if ((flag & 1) != 0)
            {
                if (type >= 0) StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            SkillAttack.AreaTemp[2] = 0;
            var f = flag | SkillFlag.Preamble | SkillFlag.BctParty | SkillFlag.BctSelf | 1;
            SkillAttack.ForEachInRange(map, target, map.Data.Skills.Get(SkillId)!.GetSplash(lv), src, f, t =>
            {
                if (t is Player) UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f);
            });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class EarthDrive() : SplashSkillImpl(LG_EARTHDRIVE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            Animation(map, src, target, SkillId, lv, tick);
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            SkillUnits.RemoveUnitsInArea(map, src.X - i, src.Y - i, src.X + i, src.Y + i); // skill_cell_overlap around the caster (earthdrive.cpp:22)
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, i, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 380 * lv + src.Status.Str + src.Status.Vit;
            if (src.Unit is Player sd && sd.Sc.Has(ImperialGuardSc.ShieldPower))
                ratio += lv * 37 * SkillTree.Check(sd, ImperialGuardSkills.IG_SHIELD_MASTERY); // earthdrive.cpp:34-36
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class HesperusLit() : WeaponSkillImpl(LG_HESPERUSLIT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += src.Unit?.Sc.Has(RoyalGuardSc.Inspiration) == true ? -100 + 450 * lv : -100 + 300 * lv;
            ratio += src.Status.Vit / 6;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (src is Player sd && SkillTree.Check(sd, LG_PINPOINTATTACK) is var pp and > 0 && sd.Sc.Get(RoyalGuardSc.Banding) is { Val2: > 5 })
                UnitSkill.CastEndDamageId(map, src, target, LG_PINPOINTATTACK, 1 + map.Random.Next(pp), tick, 0);
            // applyCounterAdditionalEffects (hesperuslit.cpp:16-31, called from skill_counter_additional_effect after each hit):
            // under Force of Vanguard, as many rage counters as its maximum, up to that maximum
            if (src is Player rsd && rsd.Sc.Get(RoyalGuardSc.ForceOfVanguard) is { } fov)
                for (var i = 0; i < fov.Val3; i++)
                    SpiritBalls.Add(map, rsd, UnitSkill.Time(map, LG_FORCEOFVANGUARD, 1), fov.Val3);
        }
    }

    /// <summary>LG_BANDING: start or stop Banding; the unit around the caster slows enemies (UNT_BANDING).</summary>
    public sealed class Banding() : SkillImpl(LG_BANDING)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (src.Sc.Has(RoyalGuardSc.Banding)) StatusChange.End(map, src, RoyalGuardSc.Banding);
            else if (SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick) is { } g)
            {
                g.Limit = int.MaxValue; // limit -1: the unit is kept while SC_BANDING runs (skill.cpp:6058-6059, 12334-12345)
                StatusChange.ScStart4(map, src, src, RoyalGuardSc.Banding, 100, lv, 0, 0, g.GroupId, UnitSkill.Time(map, SkillId, lv));
            }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>skill_banding_count: the party members on the map within the Banding area, 0 without a party.</summary>
    public static int BandingCount(MapInstance map, Player sd)
    {
        if ((sd.Character.PartyId ?? 0) == 0) return 0;
        var range = map.Data!.Skills.Get(LG_BANDING)?.GetSplash(1) ?? 3;
        var n = map.Units.OfType<Player>().Count(m => m.Character.PartyId == sd.Character.PartyId && !m.IsDead
            && Math.Abs(m.X - sd.X) <= range && Math.Abs(m.Y - sd.Y) <= range && !Items.Autotrade.IsOn(m));
        return Math.Clamp(n, 0, 12); // MAX_PARTY
    }

    /// <summary>skill_unit_onplace_timer UNT_BANDING (skill.cpp:7451-7453): enemies inside get SC_BANDING_DEFENCE.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId == LG_KINGS_GRACE) // skill_unit_onplace UNT_KINGS_GRACE (skill.cpp:6650-6658)
        {
            if (bl.Sc.Has(RoyalGuardSc.KingsGrace)) return true;
            var state = SkillFlag.BctSelf | SkillFlag.BctParty;
            if (!(map.World is { } w && (WoeBattle.FlagVs(w, map.Name) || WoeBattle.FlagVs2(w, map.Name)))) state |= SkillFlag.BctGuild; // !map_flag_vs && !map_flag_gvg2
            if (SkillUnits.UnitCheckTarget(map, g, ss, bl, state) > 0)
                StatusChange.ScStart4(map, ss, bl, RoyalGuardSc.KingsGrace, 100, g.SkillLv, 0, ss.Id, 0, g.Limit);
            return true;
        }
        if (g.SkillId != LG_BANDING) return false;
        if (!bl.Sc.Has(RoyalGuardSc.Banding) && SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) > 0
            && !bl.Sc.Has(RoyalGuardSc.BandingDefence))
            StatusChange.ScStart1(map, ss, bl, RoyalGuardSc.BandingDefence,
                Combat.Side(ss).Level / 5 + g.SkillLv * 5 - Combat.StatusOf(bl).Agi / 10, 90, UnitSkill.Time2(map, g.SkillId, g.SkillLv));
        return true;
    }

    // ---- checks ----

    /// <summary>skill_check_condition_castbegin (skill.cpp:8826-8832): no Prestige in Banding unless Inspired.</summary>
    public static bool CheckCastBegin(MapInstance map, Player p, SkillData s, int lv)
    {
        if (s.Id == LG_PRESTIGE && !p.Sc.Has(RoyalGuardSc.Inspiration) && p.Sc.Has(RoyalGuardSc.Banding))
        {
            UnitSkill.Fail(p, s.Id);
            return false;
        }
        return true;
    }

    // ---- status calc ----

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(RoyalGuardSc.Prestige) is { } pr) s.Def += pr.Val3;
        if (sc.Get(RoyalGuardSc.Banding) is { Val2: > 1 } bd) s.Def += 6 * bd.Val1;
        if (sc.Get(RoyalGuardSc.Inspiration) is { } ins) s.Hit += 12 * ins.Val1;
    }

    /// <summary>SC_INSPIRATION's stat bonus (status.cpp:6793-7138).</summary>
    public static int AllStats(StatusChanges sc) => sc.Get(RoyalGuardSc.Inspiration)?.Val3 ?? 0;

    public static int Watk(StatusChanges sc) => (sc.Get(RoyalGuardSc.ShieldSpellAtk)?.Val2 ?? 0) + (sc.Get(RoyalGuardSc.Inspiration)?.Val2 ?? 0);

    public static int Matk(StatusChanges sc) => (sc.Get(RoyalGuardSc.Inspiration)?.Val2 ?? 0) + (sc.Get(RoyalGuardSc.ShieldSpellAtk)?.Val2 ?? 0);

    public static int MaxHpRate(StatusChanges sc) => 3 * (sc.Get(RoyalGuardSc.ForceOfVanguard)?.Val1 ?? 0) + 4 * (sc.Get(RoyalGuardSc.Inspiration)?.Val1 ?? 0);

    /// <summary>battle_calc_defense_reduction (battle.cpp:4759-4763): the target's DEF rate in Force of Vanguard (0 = none).</summary>
    public static int DefRate(Unit? target) => 2 * (target?.Sc.Get(RoyalGuardSc.ForceOfVanguard)?.Val1 ?? 0);

    /// <summary>battle_status_block_damage (battle.cpp:1617-1620): Prestige may evade a magic hit. True = blocked.</summary>
    /// <summary>battle_status_block_damage (battle.cpp:1481): nothing hurts a unit under King's Grace.</summary>
    public static bool KingsGraceBlocks(Unit target) => !target.Sc.Empty && target.Sc.Has(RoyalGuardSc.KingsGrace);

    /// <summary>battle_check_target (battle.cpp:8010): a player under SC_KINGS_GRACE (the target's master) is no enemy
    /// of anything whose master is not a player.</summary>
    public static bool KingsGraceShields(Unit src, Unit target)
    {
        var t = WoeBattle.Master(target);
        if (t is not Player tp || tp.Sc.Empty || !tp.Sc.Has(RoyalGuardSc.KingsGrace)) return false;
        var s = WoeBattle.Master(src);
        return s != t && s is not Player;
    }

    /// <summary>skill_unit_onleft (skill.cpp:7742-7749): leaving the cells ends King's Grace.</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        if (bl.Sc.Has(RoyalGuardSc.KingsGrace) && !SkillUnits.Groups(map).Any(g => g.SkillId == LG_KINGS_GRACE && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
            StatusChange.End(map, bl, RoyalGuardSc.KingsGrace);
    }

    public static bool PrestigeEvades(Unit target, int flag, IBattleRandom rnd) =>
        (flag & 0x02) != 0 && target.Sc.Get(RoyalGuardSc.Prestige) is { } p && rnd.Next(100) < p.Val2;

    /// <summary>battle_calc_damage (battle.cpp:1937-1938): a weapon hit may give the Royal Guard a rage counter.</summary>
    public static void OnHit(Unit? target, int flag, IBattleRandom rnd)
    {
        if (target is not Player sd || sd.Map is not { } map || sd.Sc.Get(RoyalGuardSc.ForceOfVanguard) is not { } fov) return;
        if ((flag & 0x01) != 0 && rnd.Next(100) < fov.Val2)
            SpiritBalls.Add(map, sd, UnitSkill.Time(map, LG_FORCEOFVANGUARD, fov.Val1), fov.Val3);
    }

    /// <summary>battle_attack_sc_bonus (battle.cpp:4666-4669): Exceed Break raises the next normal attack.</summary>
    public static int NormalAttackRate(Unit? src, int skillId) => skillId == 0 ? src?.Sc.Get(RoyalGuardSc.ExeedBreak)?.Val2 ?? 0 : 0;

    /// <summary>battle_weapon_attack (battle.cpp:7346-7347): the normal attack uses up Exceed Break.</summary>
    public static void AfterNormalAttack(MapInstance map, Unit src)
    {
        if (src.Sc.Has(RoyalGuardSc.ExeedBreak)) StatusChange.End(map, src, RoyalGuardSc.ExeedBreak);
    }

    // ---- status hooks ----

    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type) => null;

    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        var sd = bl as Player;
        switch (type)
        {
            case RoyalGuardSc.KingsGrace: // status.cpp:12466-12470
                val2 = 3 + val1;
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case RoyalGuardSc.ReflectDamage:
                val2 = 10 * val1; // reflect reduction amount
                val4 = (int)(tick / 1000); // SP cycles
                tickTime = 1000;
                break;
            case RoyalGuardSc.ForceOfVanguard:
                val2 = 8 + 12 * val1; // chance
                val3 = 5 + 2 * val1; // max rage counters
                tick = StatusChange.Infinite;
                tickTime = 10000;
                break;
            case RoyalGuardSc.ExeedBreak:
                val2 = 150 * val1;
                if (sd is not null)
                {
                    if (sd.EquippedAt(EquipPos.HandR) is { } w && map.Data!.Items.Get(w.NameId) is { Type: ItemType.Weapon } d)
                        val2 += 15 * sd.Character.JobLevel + d.Weight / 10 * d.WeaponLevel * sd.Character.BaseLevel / 100;
                }
                else val2 += 750; // monsters
                break;
            case RoyalGuardSc.Prestige:
            {
                var st = Combat.StatusOf(bl);
                var lv = Combat.Side(bl).Level;
                val2 = (st.Int + st.Luk) * val1 / 20 * lv / 200 + val1; // chance to evade magic damage
                var defender = sd is not null ? SkillTree.Check(sd, CR_DEFENDER) : map.Data!.Skills.Get(CR_DEFENDER)?.MaxLevel ?? 0;
                val3 = (val1 * 15 + 10 * defender) * lv / 100; // DEF
                break;
            }
            case RoyalGuardSc.ShieldSpellHp:
                val2 = 5; // 5 % HP every 3 seconds
                tickTime = 3000;
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                break;
            case RoyalGuardSc.ShieldSpellSp:
                val2 = 3; // 3 % SP every 5 seconds
                tickTime = 5000;
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                break;
            case RoyalGuardSc.ShieldSpellAtk:
                val2 = 150; // WATK / MATK
                break;
            case RoyalGuardSc.Banding:
                val2 = sd is not null ? BandingCount(map, sd) : 1;
                tickTime = 5000;
                break;
            case RoyalGuardSc.Inspiration:
                val2 = 40 * val1; // ATK / MATK
                val3 = 6 * val1; // all stats
                val4 = (int)(tick / 5000);
                tickTime = 5000;
                ClearDebuffs(map, bl); // status_change_clear_buffs(bl, SCCB_DEBUFFS)
                break;
        }
    }

    /// <summary>status_change_clear_buffs(bl, SCCB_DEBUFFS): the Debuff statuses and the debuff bonus scripts.</summary>
    private static void ClearDebuffs(MapInstance map, Unit bl)
    {
        var data = map.Data!;
        foreach (var e in bl.Sc.All.ToList())
            if (data.StatusChanges.Get(e.Type) is { } scdb && scdb.Flags.Contains("Debuff") && !scdb.Flags.Contains("NoClearbuff"))
                StatusChange.End(map, bl, e.Type);
        if (bl is Player p) BonusScripts.ClearBuffs(map, p, data, BonusScripts.SccbDebuffs);
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        var st = Combat.StatusOf(bl);
        switch (e.Type)
        {
            case RoyalGuardSc.KingsGrace: // status.cpp:14965-14970: val2 % of Max HP a second
                if (--e.Val4 >= 0)
                {
                    SkillHelpers.Heal(map, bl, (int)(Combat.MaxHp(bl) * (long)e.Val2 / 100), 0);
                    return 1000;
                }
                return 0;
            case RoyalGuardSc.ForceOfVanguard: // status.cpp:14743-14747
                return StatusChange.Charge(map, bl, 0, 24 - 4 * e.Val1) ? 10000 : 0;
            case RoyalGuardSc.Banding: // status.cpp:14749-14755
                if (!StatusChange.Charge(map, bl, 0, 7 - e.Val1)) return 0;
                e.Val2 = bl is Player sd ? BandingCount(map, sd) : 1;
                return 5000;
            case RoyalGuardSc.ReflectDamage: // status.cpp:14757-14763
                if (--e.Val4 > 0) return StatusChange.Charge(map, bl, 0, 10) ? 1000 : 0;
                return 0;
            case RoyalGuardSc.Inspiration: // status.cpp:14811-14819
                if (--e.Val4 >= 0)
                    return StatusChange.Charge(map, bl, st.MaxHp * (35 - 5 * e.Val1) / 1000, st.MaxSp * (45 - 5 * e.Val1) / 1000) ? 5000 : 0;
                return 0;
            case RoyalGuardSc.ShieldSpellHp or RoyalGuardSc.ShieldSpellSp: // status.cpp:14821-14831, then the interval rule
            {
                var hp = e.Type == RoyalGuardSc.ShieldSpellHp;
                var interval = hp ? 3000 : 5000;
                if (e.Val4 >= 0)
                {
                    if (hp && Combat.Hp(bl) < Combat.MaxHp(bl)) SkillHelpers.Heal(map, bl, Combat.MaxHp(bl) * e.Val2 / 100, 0);
                    else if (!hp && bl is Player p && p.Character.Sp < p.Character.MaxSp) SkillHelpers.Heal(map, bl, 0, p.Character.MaxSp * e.Val2 / 100);
                }
                if (e.Val4 >= 100)
                {
                    var next = Math.Min(e.Val4, interval);
                    e.Val4 -= interval;
                    return next;
                }
                return 0;
            }
        }
        return null;
    }

    /// <summary>status_change_end (status.cpp:13757-13765): Banding takes its unit down.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == RoyalGuardSc.Banding && e.Val4 != 0 && SkillUnits.Group(map, e.Val4) is { } g) SkillUnits.DelGroup(map, g);
    }
}
