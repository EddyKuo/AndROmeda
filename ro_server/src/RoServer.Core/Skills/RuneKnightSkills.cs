// Rune Knight skills. Ported from rathena src/map/skills/swordman/enchantblade.cpp, sonicwave.cpp, windcutter.cpp,
// ignitionbreak.cpp, hundredspear.cpp, phantomthrust.cpp, stormblast.cpp, dragonbreath.cpp, dragonhowling.cpp,
// abundance.cpp, crushstrike.cpp, fightingspirit.cpp, giantgrowth.cpp, luxanima.cpp, milleniumshield.cpp, refresh.cpp,
// stonehardskin.cpp, vitalityactivation.cpp and skill_factory_swordman.cpp:254-293 (RK_DEATHBOUND is a StatusSkillImpl)
// (commit 1c33058), GPL-3.0, with:
//   status.cpp status_change_start 11828-11865 (SC_FEAR, SC_DEATHBOUND, SC_STONEHARDSKIN, SC_REFRESH, SC_MILLENNIUMSHIELD,
//   SC_ABUNDANCE, SC_GIANTGROWTH, SC_LUXANIMA), status_change_end 13821-13823, status_change_timer 14577-14582;
//   status_calc_str 6789-6790, status_calc_watk 7371-7372, status_calc_hit / flee 7575-7576 / 7683-7684 (SC_FEAR),
//   status_calc_def / mdef 7790-7791 / 7948-7949, status_calc_fix_aspd 8385-8386; SC_FEAR's NoMove 5622-5625;
//   dragon riding: status_base_amotion_pc 2396-2397, max_weight 3682-3683, the move haste 8052, battle.cpp
//   battle_addmastery 2348-2356 (KN_SPEARMASTERY + RK_DRAGONTRAINING);
//   battle.cpp: Dragon Breath's base damage 4078-4097 and battle_skill_stacks_masteries_vvs 3403-3404,
//   SC_CRUSHSTRIKE / SC_GIANTGROWTH in the normal attack ratio 4446-4463, SC_ENCHANTBLADE on normal attacks
//   5240-5252, SC_GIANTGROWTH's 2.5x chance 7362-7363, SC_MILLENNIUMSHIELD in battle_status_block_damage 1505-1517,
//   SC_DEATHBOUND in battle_calc_return_damage 6850-6859;
//   rune crafting: skill.cpp skill_produce_mix RK_RUNEMASTERY 12904, 13014-13052, 13397-13400, 13451-13454 (ProduceMix.cs)
//   and script.cpp BUILDIN_FUNC(makerune) 22789-22798 (Game API Unit.OpenRuneList).
// Coverage: RK_ENCHANTBLADE, RK_SONICWAVE, RK_DEATHBOUND, RK_HUNDREDSPEAR, RK_WINDCUTTER, RK_IGNITIONBREAK,
// RK_DRAGONTRAINING (riding), RK_DRAGONBREATH, RK_DRAGONBREATH_WATER, RK_DRAGONHOWLING, RK_RUNEMASTERY (crafting),
// RK_MILLENNIUMSHIELD, RK_CRUSHSTRIKE, RK_REFRESH, RK_GIANTGROWTH, RK_STONEHARDSKIN, RK_VITALITYACTIVATION,
// RK_STORMBLAST, RK_FIGHTINGSPIRIT, RK_ABUNDANCE, RK_PHANTOMTHRUST, RK_LUXANIMA. Runes are used through their item
// scripts (unitskilluseid).
// Also: SC_LUXANIMA's HP / SP (status.cpp:3242-3243, 3377-3378), its size / crit / short / long ATK bonuses (4873-4878)
// and Storm Blast autocast (skill.cpp:1401-1402); SC_VITALITYACTIVATION's 1.5x item heal (pc.cpp:10759, in
// ItemUsePort.ItemHeal) and halved reflection (battle.cpp:5364-5365, StatusDamage.Reflect); SC_STONEHARDSKIN breaking the
// attacker's weapon on any hit (battle.cpp:1907-1912, from StatusDamage.Reduce);
// Phantom Thrust on party members (skill_castend_id_check 4793-4800: PartyOnly adds BCT_PARTY, so it pulls them too).
// Dragon Breath's long_attack_atk_rate cardfix (battle.cpp:5720-5746) is #ifndef RENEWAL, so it does not apply here.
// SC_DRAGONIC_AURA and SC_CHARGINGPIERCE are in DragonKnightSkills.cs.
// Left out: Dragon Breath's Fog Wall / trap / Ice Wall rules, the Dragon Breath hit on hidden targets only shows
// (clif_skill_nodamage), Wind Cutter's self damage packet.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Rune Knight sc_type values (status.hpp).</summary>
public static class RuneKnightSc
{
    public const int Fear = 309, EnchantBlade = 312, DeathBound = 313, MillenniumShield = 314, CrushStrike = 315, Refresh = 316,
        GiantGrowth = 318, StoneHardSkin = 319, VitalityActivation = 320, StormBlast = 321, FightingSpirit = 322, Abundance = 323,
        LuxAnima = 743;
}

public static class RuneKnightSkills
{
    public const int RK_ENCHANTBLADE = 2001, RK_SONICWAVE = 2002, RK_DEATHBOUND = 2003, RK_HUNDREDSPEAR = 2004, RK_WINDCUTTER = 2005,
        RK_IGNITIONBREAK = 2006, RK_DRAGONTRAINING = 2007, RK_DRAGONBREATH = 2008, RK_DRAGONHOWLING = 2009, RK_RUNEMASTERY = 2010,
        RK_MILLENNIUMSHIELD = 2011, RK_CRUSHSTRIKE = 2012, RK_REFRESH = 2013, RK_GIANTGROWTH = 2014, RK_STONEHARDSKIN = 2015,
        RK_VITALITYACTIVATION = 2016, RK_STORMBLAST = 2017, RK_FIGHTINGSPIRIT = 2018, RK_ABUNDANCE = 2019, RK_PHANTOMTHRUST = 2020,
        RK_DRAGONBREATH_WATER = 5004, RK_LUXANIMA = 5005;
    private const int LkSpiralPierce = 397, KnSpearMastery = 55;
    private const int FailToTarget = 11;
    /// <summary>The produce group of the runes (clif_skill_produce_mix_list(sd, RK_RUNEMASTERY, 24)).</summary>
    public const int RuneTrigger = 24;
    // the rune ranks of skill_produce_mix (itemdb.hpp)
    private const int ItemIdBerkana = 12727, ItemIdNauthiz = 12725, ItemIdUruz = 12726, ItemIdIsa = 12728, ItemIdWyrd = 12729,
        ItemIdRaido = 12730, ItemIdThurisaz = 12731, ItemIdHagalaz = 12732, ItemIdOthila = 12733;

    public static void Register(Action<SkillImpl> add)
    {
        add(new EnchantBlade());
        add(new SonicWave());
        add(new StatusSkillImpl(RK_DEATHBOUND));
        add(new HundredSpear());
        add(new WindCutter());
        add(new IgnitionBreak());
        add(new DragonBreath(RK_DRAGONBREATH));
        add(new DragonBreath(RK_DRAGONBREATH_WATER));
        add(new DragonHowling());
        add(new PhantomThrust());
        add(new StormBlast());
        add(new RuneSkill(RK_GIANTGROWTH, 1));
        add(new RuneSkill(RK_VITALITYACTIVATION, 2));
        add(new RuneSkill(RK_STONEHARDSKIN, 4));
        add(new RuneSkill(RK_ABUNDANCE, 6));
        add(new RuneSkill(RK_CRUSHSTRIKE, 7));
        add(new RuneSkill(RK_REFRESH, 8));
        add(new RuneSkill(RK_MILLENNIUMSHIELD, 9));
        add(new FightingSpirit());
        add(new LuxAnima());
    }

    private static int Lv(Unit u, int skillId) => u is Player p ? SkillTree.Check(p, skillId) : 0;

    private static int ScOf(MapInstance map, int skillId) => map.Data!.Skills.Get(skillId)?.Sc ?? -1;

    public sealed class EnchantBlade() : SkillImpl(RK_ENCHANTBLADE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var st = Combat.StatusOf(src);
            var val2 = (100 + 20 * lv) * Combat.Side(src).Level / 100 + st.Int;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, ScOf(map, SkillId), 100, lv, val2, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class SonicWave() : WeaponSkillImpl(RK_SONICWAVE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1050 + 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += hitRate * 3 * lv / 100;
    }

    public sealed class HundredSpear() : SplashSkillImpl(RK_HUNDREDSPEAR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 600 + 200 * lv;
            if (src.Unit is Player sd) ratio += 50 * SkillTree.Check(sd, LkSpiralPierce);
            if (src.Unit?.Sc.Get(DragonKnightSc.DragonicAura) is { } aura) ratio += aura.Val1 * 160; // hundredspear.cpp:25-27
            if (src.Unit?.Sc.Get(DragonKnightSc.ChargingPierceCount) is { Val1: >= 10 }) ratio *= 2; // hundredspear.cpp:28-29
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class WindCutter() : SplashSkillImpl(RK_WINDCUTTER)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is not Player) return;
            var w = src.Status.WeaponType1;
            if (src.Status.Weapon is W1hSpear or W2hSpear) d.Flag |= BfLong;
            if (w == W2hSword) d.Div = 2;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit is Player)
            {
                var w = src.Status.WeaponType1;
                if (w == W2hSword) ratio += -100 + 250 * lv;
                else if (w is W1hSpear or W2hSpear) ratio += -100 + 400 * lv;
                else ratio += -100 + 300 * lv;
            }
            else ratio += -100 + 300 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    public sealed class IgnitionBreak() : SplashSkillImpl(RK_IGNITIONBREAK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 450 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv); // PACKETVER >= 20180207
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f), skillUnits: true);
        }
    }

    /// <summary>RK_DRAGONBREATH (fire, Burning) and RK_DRAGONBREATH_WATER (water, Freezing).</summary>
    public sealed class DragonBreath(int skillId) : SplashSkillImpl(skillId)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == RK_DRAGONBREATH)
                StatusChange.ScStart4(map, src, target, RangerSc.Burning, 15, lv, 1000, src.Id, 0, UnitSkill.Time(map, SkillId, lv));
            else StatusChange.ScStart1(map, src, target, RangerSc.Freezing, 15, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Hiding)) UnitSkill.NoDamage(map, src, src, SkillId, lv);
            else SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>modifyElement of Dragon Breath: Lux Anima / Giant Growth (fire) and Lux Anima / Fighting Spirit (water).</summary>
    public static int? Element(Unit src, int skillId)
    {
        var sc = src.Sc;
        return skillId switch
        {
            RK_DRAGONBREATH when sc.Has(RuneKnightSc.LuxAnima) => EleDark, // Lux Anima has priority over Giant Growth
            RK_DRAGONBREATH when sc.Has(RuneKnightSc.GiantGrowth) => EleHoly,
            RK_DRAGONBREATH_WATER when sc.Has(RuneKnightSc.LuxAnima) => EleNeutral, // Lux Anima has priority over Fighting Spirit
            RK_DRAGONBREATH_WATER when sc.Has(RuneKnightSc.FightingSpirit) => EleGhost,
            _ => null,
        };
    }

    public static bool IsDragonBreath(int skillId) => skillId is RK_DRAGONBREATH or RK_DRAGONBREATH_WATER;

    /// <summary>battle_calc_skill_base_damage for Dragon Breath: (HP / 50 + max SP / 4) * lv, scaled by level and Dragon Training.</summary>
    public static long DragonBreathDamage(BattleUnit src, int lv)
    {
        var u = src.Unit;
        var hp = u is null ? 0 : Combat.Hp(u);
        var maxSp = u is Player p ? p.Character.MaxSp : src.Status.MaxSp;
        long damagevalue = (hp / 50 + maxSp / 4) * lv;
        if (src.Level > 100) damagevalue = damagevalue * src.Level / 100;
        return DragonKnightSkills.DragonBreathAura(src, damagevalue, u is Player sd ? SkillTree.Check(sd, RK_DRAGONTRAINING) : 0); // battle.cpp:4081-4092
    }

    public sealed class DragonHowling() : SkillImpl(RK_DRAGONHOWLING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), 50 + 6 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            SkillAttack.AreaTemp[2] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Preamble | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f), preamble: (SkillId, lv, tick));
        }
    }

    public sealed class PhantomThrust() : WeaponSkillImpl(RK_PHANTOMTHRUST)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            // ATK = [{(Skill Level x 50) + (Spear Master Level x 10)} x Caster's Base Level / 150] %
            ratio += -100 + 50 * lv + 10 * (src.Unit is Player sd ? SkillTree.Check(sd, KnSpearMastery) : 5);
            RangerSkills.LvlDmod(src, ref ratio, 150);
        }

        /// <summary>skill_castend_id_check: not on the Emperium; a target out of reach fails with USESKILL_FAIL_TOTARGET.</summary>
        public override SkillFail? CheckTarget(Unit src, Unit target)
        {
            if (target is Mob { Data.Id: MobIdEmperium }) return SkillFail.Max;
            // inf = BCT_ENEMY | BCT_PARTY for another unit (skill.cpp:4785-4800)
            return Combat.IsEnemy(src, target) || (src != target && SkillAttack.CheckTarget(src, target, SkillFlag.BctParty)) ? null : (SkillFail)FailToTarget;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            src.Dir = (Dir)dir; // unit_setdir
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Knockback.Blown(map, src, target, Combat.Distance(src, target) - 1, dir, BlownFlag.None);
            if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    public sealed class StormBlast() : SplashSkillImpl(RK_STORMBLAST)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            // ATK = [{Rune Mastery Skill Level + (Caster's STR / 6)} x 100] %
            ratio += -100 + ((src.Unit is Player sd ? SkillTree.Check(sd, RK_RUNEMASTERY) : 0) + src.Status.Str / 6) * 100;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>The rune skills: the status needs RK_RUNEMASTERY at the given level (players only).</summary>
    public sealed class RuneSkill(int skillId, int mastery) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (SkillTree.Check(sd, RK_RUNEMASTERY) < mastery)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else if (SkillId == RK_STONEHARDSKIN) UnitSkill.Fail(sd, SkillId, SkillFail.HpInsufficient);
        }
    }

    public sealed class FightingSpirit() : SkillImpl(RK_FIGHTINGSPIRIT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var rm = src is Player sd ? SkillTree.Check(sd, RK_RUNEMASTERY) : map.Data!.Skills.Get(RK_RUNEMASTERY)?.MaxLevel ?? 10;
            // val1: ATK bonus, val2: ASPD boost RK_RUNEMASTERY level * 4
            StatusChange.ScStart2(map, src, target, ScOf(map, SkillId), 100, 70 + 7 * rm, 4 * rm, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class LuxAnima() : SkillImpl(RK_LUXANIMA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            ClownSkills.ClearBuffs(map, target, BonusScripts.SccbLuxanima); // status_change_clear_buffs: the RemoveOnLuxAnima statuses and the bonus_scripts (luxanima.cpp:15)
            StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>battle_calc_damage (battle.cpp:1907-1912): SC_STONEHARDSKIN strips a monster's weapon or breaks the attacker's.</summary>
    public static void StoneHardSkinHit(Unit src, Unit target, long damage, int flag)
    {
        if (damage <= 0 || target.Sc.Get(RuneKnightSc.StoneHardSkin) is not { } e || src.Map is not { } map) return;
        if (src is Mob) StatusChange.ScStart1(map, src, src, StripSc.StripWeapon, 30, 0, UnitSkill.Time2(map, RK_STONEHARDSKIN, e.Val1));
        else if ((flag & (BfWeapon | BfShort)) != 0) EquipBreak.Break(map, src, src, EquipBreak.EqpWeapon, 3000, SkillFlag.BctSelf);
    }

    // ---- status hooks (ThirdJobHooks.cs) ----

    /// <summary>status_change_start checks: Stone Hard Skin costs 20% of the HP (false when it cannot be paid).</summary>
    public static bool? Check(MapInstance map, Unit bl, int type)
    {
        if (type != RuneKnightSc.StoneHardSkin) return null;
        return StatusChange.Charge(map, bl, Combat.Hp(bl) / 5, 0) ? null : false; // 20% of HP
    }

    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case RuneKnightSc.Fear:
                StatusChange.ScStart1(map, src, bl, RangerSc.Ankle, 100, 0, 2000);
                break;
            case RuneKnightSc.DeathBound:
                val2 = 500 + 100 * val1;
                break;
            case RuneKnightSc.StoneHardSkin:
                if (bl is Player sd) val1 = sd.Character.JobLevel * SkillTree.Check(sd, RK_RUNEMASTERY) / 4; // DEF / MDEF increase
                break;
            case RuneKnightSc.Refresh:
                SkillHelpers.Heal(map, bl, Combat.MaxHp(bl) * 25 / 100, 0);
                RefreshClear(map, bl);
                break;
            case RuneKnightSc.MillenniumShield:
            {
                var chance = map.Random.Next(100);
                val2 = chance < 20 ? 4 : chance < 50 ? 3 : 2; // shield count
                val3 = 1000; // shield HP
                ShowShields(map, bl, val2);
                break;
            }
            case RuneKnightSc.Abundance:
                val4 = (int)(tick / 10000);
                tickTime = 10000;
                break;
            case RuneKnightSc.GiantGrowth:
                val2 = 30; // damage success rate and STR increase
                break;
            case RuneKnightSc.LuxAnima:
                val2 = 15; // Storm Blast success %
                val3 = 30; // damage / HP / SP % increase
                break;
        }
    }

    /// <summary>status_change_clear_buffs(bl, SCCB_REFRESH): the statuses flagged RemoveOnRefresh plus the bonus scripts.</summary>
    private static void RefreshClear(MapInstance map, Unit bl)
    {
        if (map.Data is not { } data) return;
        foreach (var e in bl.Sc.All.ToList())
            if (data.StatusChanges.Get(e.Type) is { } db && db.Flags.Contains("RemoveOnRefresh")) StatusChange.End(map, bl, e.Type);
        if (bl is Player p) BonusScripts.ClearBuffs(map, p, data, BonusScripts.SccbRefresh);
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == RuneKnightSc.MillenniumShield) ShowShields(map, bl, 0); // status.cpp:13821-13823
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != RuneKnightSc.Abundance) return null;
        if (--e.Val4 <= 0) return 0;
        SkillHelpers.Heal(map, bl, 0, 60);
        return 10000;
    }

    /// <summary>clif_millenniumshield: ZC_MILLENNIUMSHIELD to the area.</summary>
    public static void ShowShields(MapInstance map, Unit bl, int shields) =>
        map.SendArea(bl.X, bl.Y, new ZcMillenniumshield { Aid = (uint)bl.Id, Num = (short)shields, State = 0 });

    // ---- status calc ----

    public static int Str(StatusChanges sc) => sc.Get(RuneKnightSc.GiantGrowth)?.Val2 ?? 0;
    public static int Watk(StatusChanges sc) => sc.Get(RuneKnightSc.FightingSpirit)?.Val1 ?? 0;
    public static int Def(StatusChanges sc) => sc.Get(RuneKnightSc.StoneHardSkin)?.Val1 ?? 0;
    /// <summary>status_calc_fix_aspd: Fighting Spirit takes val2 off the attack motion (10 = 1 ASPD).</summary>
    public static int FixAspd(StatusChanges sc) => sc.Get(RuneKnightSc.FightingSpirit)?.Val2 ?? 0;
    /// <summary>SC_FEAR: hit and flee are 20% lower.</summary>
    public static bool Feared(StatusChanges sc) => sc.Has(RuneKnightSc.Fear);
    /// <summary>SC_FEAR's NoMove restriction while val2 is set.</summary>
    public static bool FearBlocksMove(Unit u) => u.Sc.Get(RuneKnightSc.Fear) is { Val2: > 0 };

    public static bool IsRidingDragon(Player p) => (p.Character.Option & UnitOption.OptionDragon) != 0;

    // ---- battle hooks ----

    /// <summary>The normal attack ratio: Crush Strike (ends it and may break the weapon), else Giant Growth for a Rune Knight.</summary>
    public static int NormalAttackRatio(MapInstance? map, BattleUnit src, BattleUnit target)
    {
        if (src.Unit is not { } u) return 0;
        var add = 0;
        if (u.Sc.Has(RuneKnightSc.CrushStrike))
        {
            if (u is Player sd && sd.EquippedAt(Data.EquipPos.HandR) is { } it && map?.Data?.Items.Get(it.NameId) is { Type: Data.ItemType.Weapon } w)
                // ATK [{Weapon Level * (Weapon Upgrade Level + 6) * 100} + (Weapon ATK) + (Weapon Weight)]%
                add += -100 + w.Weight / 10 + w.Attack + 100 * w.WeaponLevel * (it.Refine + 6);
            if (map is not null)
            {
                StatusChange.End(map, u, RuneKnightSc.CrushStrike);
                EquipBreak.Break(map, u, u, EquipBreak.EqpWeapon, 2000, SkillFlag.BctSelf);
            }
        }
        else if (u.Sc.Has(RuneKnightSc.GiantGrowth) && u is Player gp && IsRuneKnight(gp, map))
            add += map?.World is { } w && WoeBattle.FlagVs(w, map.Name) ? 125 : 250; // only half on versus-type maps
        return add;
    }

    private static bool IsRuneKnight(Player p, MapInstance? map) =>
        map?.Data?.Jobs.Get(p.Character.Class) is { } job && map.Data.Jobs.IsJob(job.MapId, 0xffff, "RUNE_KNIGHT");

    /// <summary>SC_ENCHANTBLADE: a normal attack adds val2 + MATK - the target's MDEF.</summary>
    public static long EnchantBladeDamage(BattleUnit src, BattleUnit target, IBattleRandom rnd)
    {
        if (src.Unit?.Sc.Get(RuneKnightSc.EnchantBlade) is not { } sce) return 0;
        var s = src.Status;
        long dmg = sce.Val2 + (s.MatkMax > s.MatkMin ? s.MatkMin + rnd.Next(s.MatkMax - s.MatkMin) : s.MatkMin);
        dmg -= target.Status.Mdef + target.Status.Mdef2;
        return Math.Max(dmg, 0);
    }

    /// <summary>SC_GIANTGROWTH: a short-range normal attack may hit 2.5 times as hard (val2 %).</summary>
    public static long GiantGrowth(BattleUnit src, long damage, int flag, IBattleRandom rnd) =>
        src.Unit?.Sc.Get(RuneKnightSc.GiantGrowth) is { } gg && (flag & 0x10) != 0 && rnd.Next(100) < gg.Val2 ? damage + damage * 150 / 100 : damage;

    /// <summary>battle_status_block_damage SC_MILLENNIUMSHIELD: a shield absorbs the hit; a broken one stuns the holder.</summary>
    public static bool MillenniumShield(Unit target, long damage)
    {
        if (target.Sc.Get(RuneKnightSc.MillenniumShield) is not { } sce || sce.Val2 <= 0 || damage <= 0 || target.Map is not { } map) return false;
        sce.Val3 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue); // absorb damage
        if (sce.Val3 <= 0) // shield down
        {
            sce.Val2--;
            if (sce.Val2 > 0)
            {
                ShowShields(map, target, sce.Val2);
                sce.Val3 = 1000; // next shield
            }
            else StatusChange.End(map, target, RuneKnightSc.MillenniumShield); // all shields down
            StatusChange.Start(map, null, target, Sc.Stun, 10000, 0, 0, 0, 0, 1000, ScStart.NoTickDef);
        }
        return true;
    }

    /// <summary>
    /// battle_calc_return_damage SC_DEATHBOUND: a hit from the front (or the same cell) is amplified; the attacker
    /// takes 70%, the Rune Knight 30% (returned as the new damage), and is pushed back. Null when it does not apply.
    /// </summary>
    public static long? DeathBound(MapInstance map, Unit src, Unit target, long damage, int skillId, long tick)
    {
        if (target.Sc.Get(RuneKnightSc.DeathBound) is not { } sce || skillId == 485 /* WS_CARTTERMINATION */) return null;
        if (src is Mob m && (m.Mode & Data.MobMode.StatusImmune) != 0) return null;
        if (Combat.Distance(src, target) > 0 && !MapCheckDir(SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y), (int)target.Dir)) return null;
        var rd1 = Math.Min(damage, Combat.MaxHp(target)) * sce.Val2 / 100; // amplify damage
        UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -1, 1, RK_DEATHBOUND, sce.Val1, DamageType.Normal);
        Knockback.Blown(map, target, src, map.Data!.Skills.Get(RK_DEATHBOUND)?.GetBlewCount(sce.Val1) ?? 0, (int)src.Dir, BlownFlag.None);
        StatusChange.End(map, target, RuneKnightSc.DeathBound);
        var rdamage = rd1 * 70 / 100; // target receives 70% of the amplified damage [Rytech]
        Combat.ClifDamage(map, target, src, tick, 0, Combat.StatusOf(src).Dmotion, rdamage, 1, DamageType.Endure, 0, false);
        Combat.BattleDamage(map, target, src, rdamage, 1, DamageLevel.Def, tick);
        return rd1 * 30 / 100; // received damage = 30% of amplified damage
    }

    /// <summary>map_check_dir: true when the two directions are within one step of each other.</summary>
    private static bool MapCheckDir(int s, int t)
    {
        if (s == t) return true;
        return ((s + 1) & 7) == t || ((s + 7) & 7) == t;
    }

    // ---- rune crafting (makerune, skill_produce_mix) ----

    // sd->itemid as left by makerune: the success bonus of the next rune
    private static readonly ConditionalWeakTable<Player, StrongBox<int>> RuneBonus = new();

    /// <summary>makerune &lt;% success bonus&gt;: the rune list (trigger 24) and the bonus kept in sd->itemid.</summary>
    public static void MakeRune(Player sd, GameData data, int bonus)
    {
        ProduceMix.SendList(sd, data, RK_RUNEMASTERY, RuneTrigger);
        RuneBonus.GetOrCreateValue(sd).Value = bonus;
    }

    /// <summary>skill_produce_mix RK_RUNEMASTERY: the success rate (1 = 0.01%) and how many runes one try makes.</summary>
    public static (int MakePer, int Qty) RuneRate(Player sd, int nameId, IRandom rnd)
    {
        var st = sd.Status;
        var a = 100 * (30 + 2 * SkillTree.Check(sd, RK_RUNEMASTERY));
        var b = 100 * st.Dex / 30 + 10 * (st.Luk + sd.Character.JobLevel);
        var c = 100 * Math.Clamp(RuneBonus.TryGetValue(sd, out var box) ? box.Value : 0, 0, 100); // itemid depend on makerune()
        var d = nameId switch // rune rank
        {
            ItemIdBerkana => -2000, // Rank S
            ItemIdNauthiz or ItemIdUruz => -1500, // Rank A
            ItemIdIsa or ItemIdWyrd => -1000, // Rank B
            ItemIdRaido or ItemIdThurisaz or ItemIdHagalaz or ItemIdOthila => -500, // Rank C
            _ => -1500, // not specified = -15%
        };
        var mastery = SkillTree.Check(sd, RK_RUNEMASTERY);
        var qty = mastery > 9 ? 2 + rnd.Next(5) : mastery > 4 ? 2 + rnd.Next(3) : 2;
        return (a + b + c + d, qty);
    }
}
