// Meister (MT_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/merchant/skill_factory_merchant.cpp:280-309 (which class each MT_ skill uses; MT_D_MACHINE is a plain
//     StatusSkillImpl);
//   merchant/axestomp.cpp, rushquake.cpp, rushstrike.cpp, attackmachine.cpp, sparkblaster.cpp, triplelaser.cpp,
//     mightysmash.cpp, powerfulswing.cpp, energycannonade.cpp, manufacturemachine.cpp, abrbattlewarior.cpp,
//     abrdualcannon.cpp, abrmothernet.cpp, abrinfinity.cpp (ratios, casts and the ABR summons);
//   src/map/skill.cpp:8110-8114 (AI_ABR), 9447-9459 (skill_check_condition_castend: one ABR of each kind with
//     land_skill_limit), 13171-13176 and 13298 (skill_produce_mix: MT_M_MACHINE always succeeds and makes 7 + lv),
//     13407-13411 (its success packets);
//   src/map/status.cpp:2976-3009 (status_calc_mob_: the ABR stats from the master and MT_ABR_M), 4751-4764
//     (MT_TWOAXEDEF size reduction with a two-handed axe), 4882-4885 (SC_RUSH_QUAKE2: +5% short and long attack a
//     level), 7838-7839 and 8631-8632 (SC_D_MACHINE DEF and RES), 12867-12870 (status_change_start values);
//   src/map/battle.cpp:1810-1812 (SC_RUSH_QUAKE1: weapon damage +50% on the target), 2703-2704 (battle_range_type:
//     Rush Quake and Rush Strike are melee), 7837-7848 (battle_get_exception_ai: normal monsters attack AI_ABR summons;
//     in Units/MobSummons.EnemyRule).
// SC_ABR_INFINITY makes MT_A_MACHINE free of its item (skill.cpp:10064-10066, AdjustItems); the ABR monsters' own skills
// are in SummonedMobSkills.cs; SC_ABR_DUAL_CANNON / SC_ABR_BATTLE_WARIOR boost the Mechanic skills (MechanicSkills.cs).
// The ABR limit is checked in skill_check_condition_castend (SkillImpl.CheckCastEnd); the HP bar packets of AI_ABR
// summons are in Units/MobSummons.cs (SummonHpInit / SummonHpBar).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Meister status change ids (enum sc_type at commit 1c33058).</summary>
public static class MeisterSc
{
    public const int AxeStomp = 807, DMachine = 809, AbrBattleWarior = 810, AbrDualCannon = 811, AbrMotherNet = 812,
        AbrInfinity = 813, RushQuake1 = 929, RushQuake2 = 930;
}

public static class MeisterSkills
{
    public const int MT_AXE_STOMP = 5295, MT_RUSH_QUAKE = 5296, MT_M_MACHINE = 5297, MT_A_MACHINE = 5298, MT_D_MACHINE = 5299,
        MT_TWOAXEDEF = 5300, MT_ABR_M = 5301, MT_SUMMON_ABR_BATTLE_WARIOR = 5302, MT_SUMMON_ABR_DUAL_CANNON = 5303,
        MT_SUMMON_ABR_MOTHER_NET = 5304, MT_SUMMON_ABR_INFINITY = 5305, MT_SPARK_BLASTER = 6002, MT_TRIPLE_LASER = 6003,
        MT_MIGHTY_SMASH = 6004, MT_RUSH_STRIKE = 6506, MT_POWERFUL_SWING = 6507, MT_ENERGY_CANNONADE = 6508;
    public const int MobIdAbrBattleWarior = 20834, MobIdAbrDualCannon = 20835, MobIdAbrMotherNet = 20836, MobIdAbrInfinity = 20837;

    /// <summary>skill_get_requirement (skill.cpp:10064-10067): under SC_ABR_INFINITY Attack Machine needs none of its first item.</summary>
    public static void AdjustItems(Player p, int skillId, List<(int Item, int Amount)> items)
    {
        if (skillId == MT_A_MACHINE && items.Count > 0 && p.Sc.Has(MeisterSc.AbrInfinity)) items[0] = (items[0].Item, 0);
    }

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(MT_D_MACHINE));
        add(new AxeStomp());
        add(new RushQuake());
        add(new RushStrike());
        add(new ManufactureMachine());
        add(new Splash(MT_A_MACHINE, false, lv => 150 + 700 * lv, 5));
        add(new Splash(MT_SPARK_BLASTER, true, lv => 600 + 1400 * lv, 5));
        add(new Splash(MT_ENERGY_CANNONADE, true, lv => 250 + 750 * lv, 5));
        add(new TripleLaser());
        add(new MightySmash());
        add(new PowerfulSwing());
        add(new AbrSummon(MT_SUMMON_ABR_BATTLE_WARIOR, MobIdAbrBattleWarior));
        add(new AbrSummon(MT_SUMMON_ABR_DUAL_CANNON, MobIdAbrDualCannon));
        add(new AbrSummon(MT_SUMMON_ABR_MOTHER_NET, MobIdAbrMotherNet));
        add(new AbrSummon(MT_SUMMON_ABR_INFINITY, MobIdAbrInfinity));
    }

    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);
    private static bool AxeStomped(BattleUnit src) => src.Unit?.Sc.Has(MeisterSc.AxeStomp) == true;

    // ---- status ----

    /// <summary>status_change_start values (status.cpp:12867-12870).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3)
    {
        if (type != MeisterSc.DMachine) return;
        val2 = 200 + 50 * val1; // DEF
        val3 = 20 * val1; // RES
    }

    /// <summary>status_calc_def / res (status.cpp:7838-7839, 8631-8632).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(MeisterSc.DMachine) is not { } d) return;
        s.Def += d.Val2;
        s.Res += d.Val3;
    }

    /// <summary>status_calc_pc: SC_RUSH_QUAKE2 (status.cpp:4882-4885).</summary>
    public static void PcBonus(StatusChanges sc, BonusState b)
    {
        if (sc.Get(MeisterSc.RushQuake2) is not { } r) return;
        b.ShortAttackAtkRate += 5 * r.Val1;
        b.LongAttackAtkRate += 5 * r.Val1;
    }

    /// <summary>status_calc_pc: MT_TWOAXEDEF with a two-handed axe (status.cpp:4751-4764).</summary>
    public static void PcPassives(Player p, BonusState b)
    {
        if (SkillTree.Check(p, MT_TWOAXEDEF) is not (var lv and > 0) || p.Status.Weapon != W2hAxe) return;
        int[][] bonus = [[1, 2, 3, 4, 5, 6, 7, 8, 9, 10], [2, 3, 5, 6, 8, 9, 11, 12, 14, 15], [3, 5, 7, 9, 10, 12, 13, 15, 16, 18]];
        for (var size = 0; size < 3; size++) b.WeaponSubSize[size] += bonus[size][Math.Min(lv, 10) - 1];
    }

    /// <summary>battle_calc_damage on the target (battle.cpp:1810-1812): SC_RUSH_QUAKE1, weapon hits +50%.</summary>
    public static long TargetDamage(Unit target, long damage, int flag) =>
        (flag & BfWeapon) != 0 && target.Sc.Has(MeisterSc.RushQuake1) ? damage + damage * 50 / 100 : damage;

    /// <summary>battle_range_type (battle.cpp:2703-2704): long cast range, melee damage.</summary>
    public static bool ShortRange(int skillId) => skillId is MT_RUSH_QUAKE or MT_RUSH_STRIKE;

    /// <summary>status_calc_mob_ (status.cpp:2976-3009): an ABR's stats from its master and ABR Mastery.</summary>
    public static bool AbrStatus(Mob md, Unit master, int skillId)
    {
        if (skillId is < MT_SUMMON_ABR_BATTLE_WARIOR or > MT_SUMMON_ABR_INFINITY) return false;
        if (master is not Player msd) return true;
        var st = md.Status;
        var ms = msd.Status;
        var m = SkillTree.Check(msd, MT_ABR_M);
        st.MaxHp = (5000 + 40000 * m) * ms.Vit / 100;
        st.Rhw.Atk = (2 * ms.Batk + 200 + 600 * m) * 70 / 100;
        st.Rhw.Atk2 = 2 * ms.Batk + 200 + 600 * m;
        st.Def = ms.Def + 20 * m;
        st.Mdef = ms.Mdef + 4 * m;
        st.Hit = ms.Hit + 5 * m / 2;
        st.Flee = ms.Flee + 10 * m;
        st.Speed = ms.Speed;
        md.Speed = st.Speed;
        if (skillId == MT_SUMMON_ABR_INFINITY)
        {
            st.MaxHp += 20000;
            st.Rhw.Atk += 1400; // 70% of 2000
            st.Rhw.Atk2 += 2000;
        }
        return true;
    }

    // ---- skills ----

    /// <summary>A SplashSkillImpl with a fixed ratio (base + per level + POW), optionally showing clif_skill_nodamage first.</summary>
    public class Splash(int skillId, bool animation, Func<int, int> ratio, int pow) : SplashSkillImpl(skillId)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            if (animation) UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += -100 + ratio(lv);
            r += pow * src.Status.Pow;
            Extra(src, target, lv, ref r);
            LvlDmod(src, ref r);
        }

        protected virtual void Extra(BattleUnit src, BattleUnit target, int lv, ref int ratio) { }
    }

    /// <summary>MT_AXE_STOMP (axestomp.cpp): SC_AXE_STOMP on the caster, then the splash; 3 hits with a two-handed axe.</summary>
    public sealed class AxeStomp() : Splash(MT_AXE_STOMP, false, lv => 450 + 1150 * lv, 5)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.ScStart1(map, src, target, MeisterSc.AxeStomp, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Player is { Status.Weapon: W2hAxe }) d.Div = 3;
        }
    }

    /// <summary>The jump of Rush Quake / Rush Strike (rushquake.cpp, rushstrike.cpp): onto the target, then one cell back.</summary>
    private static void Jump(MapInstance map, Unit src, Unit target, int skillId, int lv)
    {
        if (Knockback.CheckUnitMovePos(map, 5, src, target.X, target.Y, false, true))
            Knockback.Blown(map, src, src, 1, ((int)target.Dir + 4) % 8, BlownFlag.None); // map_calc_dir on the same cell: the target's facing
        UnitSkill.NoDamage(map, src, target, skillId, lv);
        Knockback.Blown(map, src); // clif_blown
    }

    /// <summary>MT_RUSH_QUAKE (rushquake.cpp): jump, SC_RUSH_QUAKE2 on the caster, splash; SC_RUSH_QUAKE1 on each target hit.</summary>
    public sealed class RushQuake() : Splash(MT_RUSH_QUAKE, false, lv => 3600 * lv, 10)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            Jump(map, src, target, SkillId, lv);
            StatusChange.ScStart1(map, src, src, MeisterSc.RushQuake2, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }

        protected override void Extra(BattleUnit src, BattleUnit target, int lv, ref int ratio)
        {
            if (target.Race is RcFormless or RcInsect) ratio += 150 * lv;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, MeisterSc.RushQuake1, 100, lv, UnitSkill.Time(map, SkillId, lv));
    }

    /// <summary>MT_RUSH_STRIKE (rushstrike.cpp): jump, then the splash.</summary>
    public sealed class RushStrike() : Splash(MT_RUSH_STRIKE, false, lv => 650 + 3750 * lv, 5)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) => Jump(map, src, target, SkillId, lv);
    }

    /// <summary>MT_MIGHTY_SMASH (mightysmash.cpp): 7 hits and more ratio under SC_AXE_STOMP.</summary>
    public sealed class MightySmash() : Splash(MT_MIGHTY_SMASH, false, lv => 80 + 240 * lv, 5)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (AxeStomped(src)) d.Div = 7;
        }

        protected override void Extra(BattleUnit src, BattleUnit target, int lv, ref int ratio)
        {
            if (!AxeStomped(src)) return;
            ratio += 20;
            ratio += 5 * src.Status.Pow;
        }
    }

    /// <summary>MT_POWERFUL_SWING (powerfulswing.cpp): more ratio under SC_AXE_STOMP.</summary>
    public sealed class PowerfulSwing() : Splash(MT_POWERFUL_SWING, true, lv => 300 + 880 * lv, 5)
    {
        protected override void Extra(BattleUnit src, BattleUnit target, int lv, ref int ratio)
        {
            if (AxeStomped(src)) ratio += 100 + 100 * lv;
        }
    }

    /// <summary>MT_TRIPLE_LASER (triplelaser.cpp): a single weapon hit.</summary>
    public sealed class TripleLaser() : WeaponSkillImpl(MT_TRIPLE_LASER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 650 + 1150 * lv;
            ratio += 12 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>MT_M_MACHINE (manufacturemachine.cpp): the device list (clif_cooking_list trigger 31, list type 7).</summary>
    public sealed class ManufactureMachine() : SkillImpl(MT_M_MACHINE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            sd.SkillState.SkillIdOld = SkillId;
            sd.SkillState.SkillLvOld = lv;
            ProduceMix.CookingList(sd, map.Data!, 31, SkillId, 1, 7);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>skill_produce_mix for MT_M_MACHINE (skill.cpp:13171-13176): 100% and 7 + lv devices; null for other skills.</summary>
    public static (int MakePer, int Qty)? MakeRate(Player sd, int skillId) =>
        skillId == MT_M_MACHINE ? (100000, 7 + (sd.SkillState.SkillIdOld == skillId ? sd.SkillState.SkillLvOld : 0)) : null;

    /// <summary>MT_SUMMON_ABR_* (abrbattlewarior.cpp and the others): the status, then an AI_ABR summon for the duration.</summary>
    public sealed class AbrSummon(int skillId, int mobId) : SkillImpl(skillId)
    {
        /// <summary>skill_check_condition_castend (skill.cpp:9447-9459): one summon of this kind per maxcount with land_skill_limit &amp; BL_PC.</summary>
        public override bool CheckCastEnd(MapInstance map, Player p, int lv)
        {
            var maxcount = map.Data!.Skills.Get(SkillId)?.GetMaxCount(lv) ?? 0;
            if ((map.Data.Battle.Get("land_skill_limit", 0xFFF) & 0x1) == 0 || maxcount <= 0) return true;
            var c = map.Units.OfType<Mob>().Count(md => md.MasterId == p.Id && md.SpecialAi == MobAiType.Abr && md.Data.Id == mobId);
            if (c < maxcount) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, time);
            MobSummons.Summon(map, src, src.X, src.Y, mobId, MobAiType.Abr, time, SkillId, lv);
        }
    }
}
