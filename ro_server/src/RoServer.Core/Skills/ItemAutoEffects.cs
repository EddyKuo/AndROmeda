// Item autospells and added status effects (bAutoSpell, bAutoSpellWhenHit, bAutoSpellOnSkill, bAddEff, bAddEff2,
// bAddEffWhenHit, bAddEffOnSkill), bSetDefRace / bSetMDefRace / bStateNoRecoverRace (RaceStatuses) and the kill gains (bSPGainValue, bSPGainRace, bHPGainValue, bLong*, bMagic*).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.cpp: pc_bonus_autospell 3126-3168, pc_bonus_autospell_onskill 3181-3201, pc_bonus_addeff 3212-3247,
//     pc_bonus_addeff_onskill 3258-3284, the cases in pc_bonus2 4554-4561 / 4714-4717, pc_bonus3 5181-5221,
//     pc_bonus4 5310-5345, pc_bonus5 5393-5412;
//   src/map/skill.cpp: skill_additional_effect 1261-1321 (addeff, addeff_onskill), 1455-1465 (race statuses) and 1491-1575 (autospell),
//     skill_onskillusage 1590-1653 (autospell3), skill_counter_additional_effect 1706-1735 (addeff_atked),
//     1759-1785 (kill gains) and 1793-1856 (autospell2).
// BonusPort records these bonuses as they come (BonusState.Deferred); Of() replays them through rathena's helpers
// once per status calculation, with the skill and status-change tables at hand.
//
// Left out: skill_pos_maxcount_check for ground autospells (not ported anywhere yet); the isServer range cap of
// skill_get_range2 (base range above 14) in the autospell_check_range test, which is off by default;
// status_change_start's delay of 100 ms; sd->state.autocast during the cast (only the SP refund in
// skill_consume_requirement reads it here); MAX_PC_BONUS. The autobonus triggers at the end of Counter and OnSkillUsage are
// Status/AutoBonus.cs.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>struct s_autospell.</summary>
public sealed class ItemAutoSpell
{
    public int Id, Lv, TriggerSkill, Rate, BattleFlag, CardId, Flag;
    public bool Lock; // bAutoSpellOnSkill: blocks the autospell from triggering again while it runs
}

/// <summary>struct s_addeffect.</summary>
public sealed class ItemAddEffect
{
    public int Sc, Rate, ArrowRate, Flag;
    public long Duration;
}

/// <summary>struct s_addeffectonskill.</summary>
public sealed class ItemAddEffectOnSkill
{
    public int Sc, Rate, SkillId, Target;
    public long Duration;
}

/// <summary>The lists rathena keeps on map_session_data: autospell, autospell2, autospell3, addeff, addeff_atked, addeff_onskill.</summary>
public sealed class ItemAutoLists
{
    public readonly List<ItemAutoSpell> AutoSpell = [], AutoSpell2 = [], AutoSpell3 = [];
    public readonly List<ItemAddEffect> AddEff = [], AddEffAtked = [];
    public readonly List<ItemAddEffectOnSkill> AddEffOnSkill = [];
}

public static class ItemAutoEffects
{
    // map.hpp e_battle_flag
    private const int BfWeaponMask = 0xf, BfRangeMask = 0xf0, BfSkillMask = 0xf00;
    // map.hpp e_atf
    private const int AtfSelf = 0x01, AtfTarget = 0x02, AtfShort = 0x04, AtfLong = 0x08, AtfWeapon = 0x10, AtfMagic = 0x20, AtfMisc = 0x40;
    // pc.hpp e_autospell_flags
    private const int ForceSelf = 0x0, ForceTarget = 0x1, ForceRandomLevel = 0x2, ForceAll = 0x3;
    private const int InfSupportSkill = 0x10;

    private static readonly ConditionalWeakTable<BonusState, ItemAutoLists> Cache = new();

    /// <summary>The lists for one status calculation (BonusState), built on first use.</summary>
    public static ItemAutoLists Of(GameData data, BonusState b) => Cache.GetValue(b, s => Build(data, s));

    public static ItemAutoLists Of(GameData data, Player sd) => Of(data, StatusCalcPort.BonusOf(sd));

    private static ItemAutoLists Build(GameData data, BonusState b)
    {
        var l = new ItemAutoLists();
        var stacking = data.Battle.Get("autospell_stacking", 0) != 0;
        foreach (var d in b.Deferred)
        {
            var v = d.Values;
            var arrow = d.LrFlag == LrFlag.Arrow;
            int V(int i) => i < v.Length ? v[i] : 0;
            switch (d.Arity, d.Type)
            {
                case (2, SpType.SP_ADDEFF): // bonus2 bAddEff,eff,n;
                    AddEff(data, l.AddEff, V(0), arrow ? 0 : V(1), arrow ? V(1) : 0, 0, 0);
                    break;
                case (2, SpType.SP_ADDEFF2): // bonus2 bAddEff2,eff,n;
                    AddEff(data, l.AddEff, V(0), arrow ? 0 : V(1), arrow ? V(1) : 0, AtfSelf, 0);
                    break;
                case (2, SpType.SP_ADDEFF_WHENHIT): // bonus2 bAddEffWhenHit,eff,n;
                    if (!arrow) AddEff(data, l.AddEffAtked, V(0), V(1), 0, 0, 0);
                    break;
                case (3, SpType.SP_AUTOSPELL): // bonus3 bAutoSpell,sk,y,n;
                    if (!arrow) AutoSpell(l.AutoSpell, V(0), V(1), V(2), 0, d.CardId, SupportOrSelf(data, V(0)) ? ForceSelf : ForceTarget, stacking);
                    break;
                case (3, SpType.SP_AUTOSPELL_WHENHIT): // bonus3 bAutoSpellWhenHit,sk,y,n;
                    if (!arrow) AutoSpell(l.AutoSpell2, V(0), V(1), V(2), BfNormal | BfSkill, d.CardId, SupportOrSelf(data, V(0)) ? ForceSelf : ForceTarget, stacking);
                    break;
                case (3, SpType.SP_ADDEFF): // bonus3 bAddEff,eff,n,y;
                    AddEff(data, l.AddEff, V(0), arrow ? 0 : V(1), arrow ? V(1) : 0, V(2), 0);
                    break;
                case (3, SpType.SP_ADDEFF_WHENHIT): // bonus3 bAddEffWhenHit,eff,n,y;
                    if (!arrow) AddEff(data, l.AddEffAtked, V(0), V(1), 0, V(2), 0);
                    break;
                case (3, SpType.SP_ADDEFF_ONSKILL): // bonus3 bAddEffOnSkill,sk,eff,n;
                    if (!arrow) AddEffOnSkill(data, l.AddEffOnSkill, V(1), V(2), V(0), AtfTarget, 0);
                    break;
                case (4, SpType.SP_AUTOSPELL): // bonus4 bAutoSpell,sk,y,n,i;
                    if (!arrow) AutoSpell(l.AutoSpell, V(0), V(1), V(2), 0, d.CardId, V(3) & ForceAll, stacking);
                    break;
                case (4, SpType.SP_AUTOSPELL_WHENHIT): // bonus4 bAutoSpellWhenHit,sk,y,n,i;
                    if (!arrow) AutoSpell(l.AutoSpell2, V(0), V(1), V(2), BfNormal | BfSkill, d.CardId, V(3) & ForceAll, stacking);
                    break;
                case (4, SpType.SP_AUTOSPELL_ONSKILL): // bonus4 bAutoSpellOnSkill,sk,x,y,n;
                    // here "force target" means the caster itself (skill.cpp:1614)
                    if (!arrow) AutoSpellOnSkill(l.AutoSpell3, V(0), V(1), V(2), V(3), d.CardId, SupportOrSelf(data, V(1)) ? ForceTarget : ForceSelf);
                    break;
                case (4, SpType.SP_ADDEFF): // bonus4 bAddEff,eff,n,y,t;
                    AddEff(data, l.AddEff, V(0), arrow ? 0 : V(1), arrow ? V(1) : 0, V(2), V(3));
                    break;
                case (4, SpType.SP_ADDEFF_WHENHIT): // bonus4 bAddEffWhenHit,eff,n,y,t;
                    if (!arrow) AddEff(data, l.AddEffAtked, V(0), V(1), 0, V(2), V(3));
                    break;
                case (4, SpType.SP_ADDEFF_ONSKILL): // bonus4 bAddEffOnSkill,sk,eff,n,y;
                    if (!arrow) AddEffOnSkill(data, l.AddEffOnSkill, V(1), V(2), V(0), V(3), 0);
                    break;
                case (5, SpType.SP_AUTOSPELL): // bonus5 bAutoSpell,sk,y,n,bf,i;
                    if (!arrow) AutoSpell(l.AutoSpell, V(0), V(1), V(2), V(3), d.CardId, V(4) & ForceAll, stacking);
                    break;
                case (5, SpType.SP_AUTOSPELL_WHENHIT): // bonus5 bAutoSpellWhenHit,sk,y,n,bf,i;
                    if (!arrow) AutoSpell(l.AutoSpell2, V(0), V(1), V(2), V(3), d.CardId, V(4) & ForceAll, stacking);
                    break;
                case (5, SpType.SP_AUTOSPELL_ONSKILL): // bonus5 bAutoSpellOnSkill,sk,x,y,n,i;
                    if (!arrow) AutoSpellOnSkill(l.AutoSpell3, V(0), V(1), V(2), V(3), d.CardId, V(4) & ForceAll);
                    break;
                case (5, SpType.SP_ADDEFF_ONSKILL): // bonus5 bAddEffOnSkill,sk,eff,n,y,t;
                    if (!arrow) AddEffOnSkill(data, l.AddEffOnSkill, V(1), V(2), V(0), V(3), V(4));
                    break;
            }
        }
        return l;
    }

    /// <summary>Support or self skills (not NoTargetSelf) are cast on the wearer (pc.cpp:5184-5185).</summary>
    private static bool SupportOrSelf(GameData data, int skillId)
    {
        if (data.Skills.Get(skillId) is not { } s) return false;
        return (s.Inf & InfSupportSkill) != 0 || ((s.Inf & InfSelfSkill) != 0 && !s.Inf2.Contains("NoTargetSelf"));
    }

    // Ported from rathena src/map/pc.cpp:3126-3168 (commit 1c33058), GPL-3.0
    private static void AutoSpell(List<ItemAutoSpell> spell, int id, int lv, int rate, int battleFlag, int cardId, int flag, bool stacking)
    {
        if (rate == 0) return;
        if ((battleFlag & BfRangeMask) == 0) battleFlag |= BfShort | BfLong; // no range defined? use both
        if ((battleFlag & BfWeaponMask) == 0) battleFlag |= BfWeapon; // no attack type defined? use weapon
        if ((battleFlag & BfSkillMask) == 0)
        {
            if ((battleFlag & (BfMagic | BfMisc)) != 0) battleFlag |= BfSkill; // these two would never trigger without BF_SKILL
            if ((battleFlag & BfWeapon) != 0) battleFlag |= BfNormal; // by default only on normal weapon attacks
        }
        foreach (var it in spell)
        {
            if ((it.CardId == cardId || it.Rate < 0 || rate < 0) && it.Id == id && it.Lv == lv && it.BattleFlag == battleFlag && it.Flag == flag)
            {
                if (!stacking && it.Rate > 0 && rate > 0) return; // stacking disabled
                it.Rate = (int)Math.Min((long)it.Rate + rate, 1000); // util::safe_addition_cap(.., 1000)
                return;
            }
        }
        spell.Add(new ItemAutoSpell { Id = id, Lv = lv, Rate = Math.Clamp(rate, -1000, 1000), BattleFlag = battleFlag, CardId = cardId, Flag = flag });
    }

    // Ported from rathena src/map/pc.cpp:3181-3201 (commit 1c33058), GPL-3.0
    private static void AutoSpellOnSkill(List<ItemAutoSpell> spell, int srcSkill, int id, int lv, int rate, int cardId, int flag)
    {
        if (rate == 0) return;
        spell.Add(new ItemAutoSpell { TriggerSkill = srcSkill, Id = id, Lv = lv, Rate = Math.Clamp(rate, -1000, 1000), CardId = cardId, Flag = flag });
    }

    /// <summary>skill_get_time2(status_db.getSkill(sc), 7), the default duration of an added effect.</summary>
    private static long DefaultDuration(GameData data, int sc) =>
        data.StatusChanges.Get(sc) is { } scdb && data.Skills.Get(scdb.Skill) is { } s ? s.GetTime2(7) : 0;

    // Ported from rathena src/map/pc.cpp:3212-3247 (commit 1c33058), GPL-3.0
    private static void AddEff(GameData data, List<ItemAddEffect> effect, int sc, int rate, int arrowRate, int flag, long duration)
    {
        if (data.StatusChanges.Get(sc) is null) return; // PC_BONUS_CHK_SC
        if ((flag & (AtfShort | AtfLong)) == 0) flag |= AtfShort | AtfLong; // default range: both
        if ((flag & (AtfTarget | AtfSelf)) == 0) flag |= AtfTarget; // default target: enemy
        if ((flag & (AtfWeapon | AtfMagic | AtfMisc)) == 0) flag |= AtfWeapon; // default type: weapon
        if (duration == 0) duration = DefaultDuration(data, sc);
        foreach (var it in effect)
        {
            if (it.Sc == sc && it.Flag == flag)
            {
                it.Rate = (int)Math.Min((long)it.Rate + rate, int.MaxValue);
                it.ArrowRate = (int)Math.Min((long)it.ArrowRate + arrowRate, short.MaxValue);
                it.Duration = Math.Max(it.Duration, duration);
                return;
            }
        }
        effect.Add(new ItemAddEffect { Sc = sc, Rate = rate, ArrowRate = arrowRate, Flag = flag, Duration = duration });
    }

    // Ported from rathena src/map/pc.cpp:3258-3284 (commit 1c33058), GPL-3.0
    private static void AddEffOnSkill(GameData data, List<ItemAddEffectOnSkill> effect, int sc, int rate, int skillId, int target, long duration)
    {
        if (data.StatusChanges.Get(sc) is null) return; // PC_BONUS_CHK_SC
        if (duration == 0) duration = DefaultDuration(data, sc);
        foreach (var it in effect)
        {
            if (it.Sc == sc && it.SkillId == skillId && it.Target == target)
            {
                it.Rate = (int)Math.Min((long)it.Rate + rate, int.MaxValue);
                it.Duration = Math.Max(it.Duration, duration);
                return;
            }
        }
        effect.Add(new ItemAddEffectOnSkill { Sc = sc, Rate = rate, SkillId = skillId, Target = target, Duration = duration });
    }

    /// <summary>The attack type and range filter of an added effect (skill.cpp:1276-1292, 1717-1732).</summary>
    private static bool Matches(ItemAddEffect it, int attackType)
    {
        if ((it.Flag & (AtfWeapon | AtfMagic | AtfMisc)) != (AtfWeapon | AtfMagic | AtfMisc))
        {
            // trigger has attack type consideration
            if (!(((it.Flag & AtfWeapon) != 0 && (attackType & BfWeapon) != 0) || ((it.Flag & AtfMagic) != 0 && (attackType & BfMagic) != 0)
                  || ((it.Flag & AtfMisc) != 0 && (attackType & BfMisc) != 0)))
                return false;
        }
        if ((it.Flag & (AtfLong | AtfShort)) != (AtfLong | AtfShort))
        {
            // trigger has range consideration
            if (((it.Flag & AtfLong) != 0 && (attackType & BfLong) == 0) || ((it.Flag & AtfShort) != 0 && (attackType & BfShort) == 0))
                return false;
        }
        return true;
    }

    /// <summary>
    /// skill_additional_effect, the item effects the attacker inflicts (bAddEff, bAddEff2, bAddEffOnSkill). They apply even when
    /// the damage was blocked, so the caller runs this before its ATK_DEF check.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:1261-1321 (commit 1c33058), GPL-3.0
    public static void OnAttack(MapInstance map, Player sd, Unit bl, int skillId, int attackType)
    {
        if (map.Data is not { } data) return;
        var l = Of(data, sd);
        if (l.AddEff.Count == 0 && l.AddEffOnSkill.Count == 0) return;
        if (skillId != WhitesmithSkills.WS_CARTTERMINATION && skillId != SkillIds.AM_DEMONSTRATION && skillId != SkillIds.CR_REFLECTSHIELD
            && skillId != MsReflectShield && skillId != GeneticSkills.GN_HELLS_PLANT_ATK)
        {
            foreach (var it in l.AddEff)
            {
                var rate = it.Rate;
                if ((attackType & BfLong) != 0) rate += it.ArrowRate; // any ranged physical attack takes status arrows into account
                if (rate == 0 || !Matches(it, attackType)) continue;
                if ((it.Flag & AtfTarget) != 0) StatusChange.Start(map, sd, bl, it.Sc, rate, 7, 0, 0, 0, it.Duration);
                if ((it.Flag & AtfSelf) != 0) StatusChange.Start(map, sd, sd, it.Sc, rate, 7, 0, 0, 0, it.Duration);
            }
        }
        if (skillId == 0) return;
        foreach (var it in l.AddEffOnSkill)
        {
            if (skillId != it.SkillId || it.Rate == 0) continue;
            if ((it.Target & AtfTarget) != 0) StatusChange.Start(map, sd, bl, it.Sc, it.Rate, 7, 0, 0, 0, it.Duration);
            if ((it.Target & AtfSelf) != 0) StatusChange.Start(map, sd, sd, it.Sc, it.Rate, 7, 0, 0, 0, it.Duration);
        }
    }

    private const int MsReflectShield = 8205; // MS_REFLECTSHIELD (mercenary)
    private const int ScDefSet = 556, ScMdefSet = 557; // status.hpp sc_type

    /// <summary>
    /// skill_additional_effect: bSetDefRace, bSetMDefRace and bStateNoRecoverRace start SC_DEFSET, SC_MDEFSET and
    /// SC_NORECOVER_STATE on a player hit by a normal attack, by the target's race.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:1455-1465 (commit 1c33058), GPL-3.0
    public static void RaceStatuses(MapInstance map, Player sd, Unit bl, int skillId)
    {
        if (skillId != 0 || bl is not Player) return; // This effect does not work with skills.
        var race = Combat.Side(bl).Race;
        if (race < 0 || race >= BonusDims.RcMax) return;
        var b = StatusCalcPort.BonusOf(sd);
        var def = b.DefSetRace[race];
        if (def.Rate != 0) StatusChange.Start(map, sd, bl, ScDefSet, def.Rate, def.Value, 0, 0, 0, def.Tick, ScStart.NoTickDef);
        var mdef = b.MdefSetRace[race];
        if (mdef.Rate != 0) StatusChange.Start(map, sd, bl, ScMdefSet, mdef.Rate, mdef.Value, 0, 0, 0, mdef.Tick, ScStart.NoTickDef);
        var norecover = b.NoRecoverStateRace[race];
        if (norecover.Rate != 0) StatusChange.Start(map, sd, bl, ScNoRecoverState, norecover.Rate, 0, 0, 0, 0, norecover.Tick);
    }

    /// <summary>skill_additional_effect, "Autospell when attacking" (bAutoSpell). The target is alive.</summary>
    // Ported from rathena src/map/skill.cpp:1491-1575 (commit 1c33058), GPL-3.0
    public static void AutoSpellOnAttack(MapInstance map, Player sd, Unit bl, int attackType, long tick)
    {
        if (map.Data is not { } data || bl.IsDead) return;
        var l = Of(data, sd);
        foreach (var it in l.AutoSpell.ToList())
        {
            if (!Triggers(it.BattleFlag, attackType)) continue; // one or more trigger conditions were not fulfilled
            if (UnitSkill.IsNotOk(map, sd, it.Id)) continue;
            var lv = it.Lv != 0 ? it.Lv : 1;
            if ((it.Flag & ForceRandomLevel) != 0) lv = map.Random.Between(1, lv);
            var rate = !sd.SkillState.ArrowAtk ? it.Rate : it.Rate / 2;
            if (map.Random.Next(1000) >= rate) continue;
            var tbl = (it.Flag & ForceTarget) != 0 ? bl : sd;
            Cast(map, data, sd, sd, bl, tbl, it.Id, lv, tick);
        }
    }

    /// <summary>skill_onskillusage, the item part: bAutoSpellOnSkill after the wearer uses the trigger skill.</summary>
    // Ported from rathena src/map/skill.cpp:1590-1653 (commit 1c33058), GPL-3.0
    public static void OnSkillUsage(MapInstance map, Player sd, Unit? bl, int skillId, long tick)
    {
        if (skillId == 0 || map.Data is not { } data) return;
        var l = Of(data, sd);
        foreach (var it in l.AutoSpell3.ToList())
        {
            if (it.TriggerSkill != skillId || it.Lock) continue; // the autospell is already running
            if (UnitSkill.IsNotOk(map, sd, it.Id)) continue;
            // DANGER DANGER: here force target actually means use yourself as target!
            var tbl = (it.Flag & ForceTarget) != 0 ? sd : bl;
            if (tbl is null) continue; // no target
            if (map.Random.Next(1000) >= it.Rate) continue;
            var lv = it.Lv != 0 ? it.Lv : 1;
            if ((it.Flag & ForceRandomLevel) != 0) lv = map.Random.Between(1, lv);
            it.Lock = true;
            try { Cast(map, data, sd, sd, bl ?? sd, tbl, it.Id, lv, tick, setDelay: false); }
            finally { it.Lock = false; }
        }
        AutoBonus.OnSkill(map, sd, skillId); // autobonus3 (skill.cpp:1655-1669, Status/AutoBonus.cs)
    }

    /// <summary>
    /// skill_counter_additional_effect, the item parts: the wearer's bAddEffWhenHit, the attacker's kill gains and the
    /// wearer's bAutoSpellWhenHit. src attacked bl.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:1706-1735, 1759-1785, 1793-1856 (commit 1c33058), GPL-3.0
    public static void Counter(MapInstance map, Unit src, Unit bl, int skillId, int attackType, long tick, int? atkedType = null)
    {
        if (map.Data is not { } data) return;
        var atked = atkedType ?? attackType; // the type before the skill's applyCounterAdditionalEffects
        if (bl is Player dstsd && (atked & BfWeaponMask) != 0) // counter effects
        {
            foreach (var it in Of(data, dstsd).AddEffAtked)
            {
                var rate = it.Rate;
                if ((atked & BfLong) != 0) rate += it.ArrowRate;
                if (rate == 0 || !Matches(it, atked)) continue;
                if ((it.Flag & AtfTarget) != 0 && src != bl) StatusChange.Start(map, src, src, it.Sc, rate, 7, 0, 0, 0, it.Duration);
                if ((it.Flag & AtfSelf) != 0 && !bl.IsDead) StatusChange.Start(map, src, bl, it.Sc, rate, 7, 0, 0, 0, it.Duration);
            }
        }
        if (src is Player sd && bl.IsDead)
        {
            var b = StatusCalcPort.BonusOf(sd);
            int sp = 0, hp = 0;
            if ((attackType & (BfWeapon | BfShort)) == (BfWeapon | BfShort))
            {
                sp += b.SpGainValue;
                var race = Combat.Side(bl).Race;
                if (race >= 0 && race < BonusDims.RcMax) sp += b.SpGainRace[race];
                sp += b.SpGainRace[BonusDims.RcAll];
                hp += b.HpGainValue;
            }
            if ((attackType & (BfWeapon | BfLong)) == (BfWeapon | BfLong))
            {
                sp += b.LongSpGainValue;
                hp += b.LongHpGainValue;
            }
            if ((attackType & BfMagic) != 0)
            {
                sp += b.MagicSpGainValue;
                hp += b.MagicHpGainValue;
            }
            // updated to force healing to allow healing through berserk
            if (hp != 0 || sp != 0) SkillHelpers.Heal(map, sd, hp, sp, data.Battle.Get("show_hp_sp_gain", 1) != 0 ? 3 : 1);
        }
        // trigger counter-spells to retaliate against damage causing skills
        if (bl is Player wearer && !bl.IsDead && !(skillId != 0 && data.Skills.Get(skillId) is { } sk && sk.Nk.Contains("NoDamage")))
        {
            foreach (var it in Of(data, wearer).AutoSpell2.ToList())
            {
                if (!Triggers(it.BattleFlag, attackType)) continue;
                var lv = it.Lv != 0 ? it.Lv : 1;
                if ((it.Flag & ForceRandomLevel) != 0) lv = map.Random.Between(1, lv);
                var rate = it.Rate;
                if ((attackType & (BfWeapon | BfLong)) == (BfWeapon | BfLong)) rate /= 2; // physical range attacks trigger half of the time
                if (UnitSkill.IsNotOk(map, wearer, it.Id)) continue;
                if (map.Random.Next(1000) >= rate) continue;
                var tbl = (it.Flag & ForceTarget) != 0 ? src : bl;
                Cast(map, data, wearer, wearer, bl, tbl, it.Id, lv, tick);
            }
        }
        // Check for player autobonuses when attacking, and when attacked (skill.cpp:1865-1916, Status/AutoBonus.cs)
        if (src is Player abSd) AutoBonus.OnAttack(map, abSd, attackType);
        if (bl is Player abDst && !bl.IsDead && !(skillId != 0 && data.Skills.Get(skillId) is { } abSk && abSk.Nk.Contains("NoDamage")))
            AutoBonus.OnHit(map, abDst, attackType);
    }

    private static bool Triggers(int battleFlag, int attackType) =>
        (battleFlag & attackType & BfWeaponMask) != 0 && (battleFlag & attackType & BfRangeMask) != 0 && (battleFlag & attackType & BfSkillMask) != 0;

    /// <summary>The shared cast of an item autospell: range check, requirement (no SP), the cast by type and the can-act delay.</summary>
    private static void Cast(MapInstance map, GameData data, Player sd, Unit caster, Unit rangeFrom, Unit tbl, int skillId, int lv, long tick, bool setDelay = true)
    {
        if (data.Skills.Get(skillId) is not { } s) return;
        var type = UnitSkill.CastTypeOf(s);
        if (data.Battle.Get("autospell_check_range", 0) != 0 && !Combat.BattleCheckRange(rangeFrom, tbl, SkillTree.Range2(caster, s, lv, data)))
            return;
        if (skillId == ProfessorSkills.PF_SPIDERWEB) type = CastType.Ground; // special case, due to its nature of coding
        UnitSkill.Consume(map, sd, s, lv, 1, autocast: true);
        switch (type)
        {
            case CastType.Ground: UnitSkill.CastEndPos2(map, caster, tbl.X, tbl.Y, skillId, lv, tick, 0); break;
            case CastType.NoDamage: UnitSkill.CastEndNoDamageId(map, caster, tbl, skillId, lv, tick, 0); break;
            case CastType.Damage: UnitSkill.CastEndDamageId(map, caster, tbl, skillId, lv, tick, 0); break;
        }
        if (setDelay) ThirdJobExtras.AutocastAfter(map, caster, skillId, lv, tick); // set canact delay
    }
}
