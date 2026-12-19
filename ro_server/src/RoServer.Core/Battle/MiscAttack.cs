// battle_calc_misc_attack (Renewal). Ported from rathena src/map/battle.cpp:6290-6690 and battle_get_misc_element
// 3529-3547, battle_apply_div_fix 4247-4257 (commit 1c33058), GPL-3.0.
// Formulas ported: TF_THROWSTONE, NPC_KILLING_AURA, the Renewal traps (HT_LANDMINE / MA_LANDMINE / HT_BLASTMINE /
// HT_CLAYMORETRAP), HT_BLITZBEAT / SN_FALCONASSAULT, NPC_SELFDESTRUCTION, NPC_SMOKING, NPC_EVILLAND, PA_GOSPEL,
// GS_FLING, HVAN_EXPLOSION, RA_CLUSTERBOMB / RA_FIRINGTRAP / RA_ICEBOUNDTRAP (with the weapon part),
// NC_MAGMA_ERUPTION_DOTDAMAGE, NPC_MAGMA_ERUPTION_DOTDAMAGE, GN_THORNS_TRAP, RL_B_TRAP, NPC_WIDESUCK,
// SU_SV_ROOTTWIST_ATK, SP_SOULEXPLOSION, SJ_NOVAEXPLOSING, NPC_CANE_OF_EVIL_EYE.
// Left out: SkillImpl::modifyElement,
// GN_FIRE_EXPANSION_ACID, NJ_ZENYNAGE / KO_MUCHANAGE (the zeny payment), NJ_ISSEN,
// is_infinite_defense (plants), GvG / BG rates,
// battle_do_reflect.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class MiscAttack
{
    // skill ids (db/re/skill_db.yml) the first-job SkillIds list does not have yet
    public const int TfThrowStone = 152, HtLandMine = 116, HtBlastMine = 122, HtClaymoreTrap = 123, HtSteelCrow = 128,
        HtBlitzBeat = 129, NpcSelfDestruction = 173, NpcSmoking = 195, NpcEvilLand = 670, PaGospel = 369,
        SnFalconAssault = 381, GsFling = 501, NpcWideSuck = 722, NpcMagmaEruptionDot = 734, NpcCaneOfEvilEye = 780,
        NpcKillingAura = 783, RaResearchTrap = 2248, RaClusterBomb = 2239, RaFiringTrap = 2253, RaIceboundTrap = 2254,
        GnThornsTrap = 2479, RlBTrap = 2555, SjNovaExplosing = 2582, SpSoulExplosion = 2610, NcMagmaEruptionDot = 5015,
        SuSvRoottwistAtk = 5030, HvanExplosion = 8016, MaLandMine = 8210;

    /// <summary>battle_calc_misc_attack.</summary>
    public static SkillDamage Calc(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, int mflag)
    {
        var sk = data.Skills.Get(skillId);
        var s = src.Status;
        var t = target.Status;
        var amotion = sk is not null && (sk.Inf & 0x02) != 0 ? 0 : s.Amotion; // INF_GROUND_SKILL
        var dmotion = t.Dmotion;
        var div = sk?.GetNum(lv) ?? 1;
        var dmgLv = DamageLevel.Def;
        var flag = BfMisc | BfSkill;
        var nk = new HashSet<string>(sk?.Nk ?? []);
        var sd = src.Player;
        if (sd is not null) sd.SkillState.ArrowAtk = false; // sd->state.arrow_atk = 0
        var ele = MiscElement(sk, lv, rnd);
        flag |= RangeType(src, target, sk, lv, data);
        int CheckSkill(int id) => sd is not null ? SkillTree.Check(sd, id) : 0;
        var blewcount = (sk?.GetBlewCount(lv) ?? 0) + SkillItemBonus.Blow(sd, skillId); // battle.cpp:6327-6330
        if (SkillImpls.Get(skillId) is { } impl) // Update Damage data based on skill (6337-6340)
        {
            var dd = new DamageData { Div = div, Blewcount = blewcount, Flag = flag, MiscFlag = mflag, Amotion = amotion, Dmotion = dmotion };
            impl.ModifyDamageData(dd, src, target, lv);
            (div, blewcount, flag, amotion, dmotion) = (dd.Div, dd.Blewcount, dd.Flag, dd.Amotion, dd.Dmotion);
        }

        long damage = NinjaGunHooks.MiscDamage(src, target, data, rnd, skillId, lv, ref div, ref flag) ?? 0; // NJ_ZENYNAGE, NJ_ISSEN, KO_MUCHANAGE
        switch (skillId)
        {
            case TfThrowStone:
                damage = sd is not null ? 50 : 30;
                flag |= BfWeapon;
                break;
            case NpcKillingAura:
                damage = 10000;
                break;
            case HtLandMine:
            case MaLandMine:
            case HtBlastMine:
            case HtClaymoreTrap:
                damage = (long)(lv * s.Dex * (3.0 + (float)src.Level / 100.0) * (1.0 + (float)s.Int / 35.0));
                damage += damage * (rnd.Next(20) - 10) / 100;
                damage += CheckSkill(RaResearchTrap) * 40;
                break;
            case HtBlitzBeat:
            case SnFalconAssault:
            {
                var steel = CheckSkill(HtSteelCrow);
                damage = lv * 20 + steel * 6 + s.Agi / 2 * 2 + s.Dex / 10 * 2;
                if (skillId == SnFalconAssault)
                {
                    // Div fix of Blitzbeat (DAMAGE_DIV_FIX2), Falcon Assault modifier
                    var bdiv = data.Skills.Get(HtBlitzBeat)?.GetNum(5) ?? 5;
                    if (bdiv > 1) damage *= bdiv; else if (bdiv < 0) damage /= -bdiv;
                    damage = damage * (150 + 70 * lv) / 100;
                }
                break;
            }
            case NpcSelfDestruction:
                damage = Combat.Hp(src.Unit);
                break;
            case NpcSmoking:
                damage = 3;
                break;
            case NpcEvilLand:
                damage = MagicAttack.Heal(src, target, data, rnd, skillId, lv, heal: false);
                break;
            case PaGospel:
                if (mflag > 0) damage = rnd.Next(4000) + 1500;
                else
                {
                    damage = rnd.Next(5000) + 3000;
                    damage -= t.Def; // RENEWAL: status_get_def
                    damage -= t.Def2;
                    if (damage < 0) damage = 0;
                }
                break;
            case GsFling:
                damage = sd is not null ? sd.Character.JobLevel : src.Level;
                break;
            case HvanExplosion:
                damage = (long)Combat.MaxHp(src.Unit) * (50 + 50 * lv) / 100;
                break;
            case RaClusterBomb:
            case RaFiringTrap:
            case RaIceboundTrap:
                damage = lv * s.Dex + s.Int * 5;
                if (src.Level > 99) damage = damage * 150 / 100 + damage * src.Level / 100; // RE_LVL_TMDMOD
                if (sd is not null)
                {
                    var research = CheckSkill(RaResearchTrap);
                    damage = research != 0 ? damage * 20 * research / (skillId == RaClusterBomb ? 50 : 100) : 0;
                }
                else damage = damage * 200 / (skillId == RaClusterBomb ? 50 : 100);
                nk.Add("IgnoreElement");
                nk.Add("IgnoreFlee");
                nk.Add("IgnoreDefCard");
                break;
            case NcMagmaEruptionDot:
                damage = 800 + 200 * lv;
                break;
            case NpcMagmaEruptionDot:
                damage = 1000 * lv;
                break;
            case GnThornsTrap:
                damage = 100 + 200 * lv + s.Int;
                break;
            case RlBTrap:
                // kRO 2014-02-12: caster's DEX, target's current HP, skill level
                damage = s.Dex * 10 + (lv * 3 * (long)Combat.Hp(target.Unit)) / 100;
                if ((target.Mode & 0x4000000u) != 0) damage /= 10; // MD_STATUSIMMUNE
                break;
            case NpcWideSuck:
                damage = (long)Combat.MaxHp(target.Unit) * 15 / 100;
                break;
            case SuSvRoottwistAtk:
                damage = 100;
                break;
            case SpSoulExplosion:
                damage = (long)Combat.Hp(target.Unit) * (20 + 10 * lv) / 100;
                break;
            case SjNovaExplosing:
                // (Base ATK + Weapon ATK) * Ratio, plus HP and SP based damage
                damage = (long)(s.Batk + s.Rhw.Atk) * (200 + 100 * lv) / 100;
                damage += Combat.MaxHp(src.Unit) / (6 - Math.Min(5, lv)) + (long)s.MaxSp * (2 * lv);
                break;
            case NpcCaneOfEvilEye:
                damage = 15000;
                break;
        }

        if (nk.Contains("SplashSplit") && mflag > 0) damage /= mflag; // divide ATK among targets

        if (!nk.Contains("IgnoreFlee"))
        {
            var hit = false;
            var opt1 = target.Unit?.Sc.Opt1 ?? 0;
            if (opt1 != 0 && opt1 != 6 && opt1 != 7) hit = true; // OPT1_STONEWAIT 6, OPT1_BURNING 7
            else
            {
                var flee = (short)t.Flee;
                short hitrate = 0; // RENEWAL default hitrate
                var agiType = data.Battle.Get("agi_penalty_type", 1);
                if (agiType != 0 && (data.Battle.Get("agi_penalty_target", (int)BlType.Pc) & (int)target.Type) != 0)
                {
                    var attackerCount = (byte)target.TargetedCount;
                    var count = data.Battle.Get("agi_penalty_count", 3);
                    var num = data.Battle.Get("agi_penalty_num", 10);
                    if (attackerCount >= count)
                    {
                        if (agiType == 1) flee = (short)(flee * (100 - (attackerCount - (count - 1)) * num) / 100);
                        else flee = (short)(flee - (attackerCount - (count - 1)) * num);
                        if (flee < 1) flee = 1;
                    }
                }
                hitrate = (short)(hitrate + s.Hit - flee);
                if (sd is not null) hitrate = (short)(hitrate + CheckSkill(SkillIds.AC_VULTURE)); // Renewal hidden Vulture's Eye hit
                hitrate = (short)Math.Clamp((int)hitrate, data.Battle.Get("min_hitrate", 5), Math.Max(data.Battle.Get("min_hitrate", 5), data.Battle.Get("max_hitrate", 100)));
                if (rnd.Next(100) < hitrate) hit = true;
            }
            if (!hit)
            {
                damage = 0;
                dmgLv = DamageLevel.Flee;
            }
        }

        // battle_calc_cardfix(BF_MISC) (battle.cpp:6642, Battle/MagicCardFix.cs)
        damage = MagicCardFix.CalcMisc(src, target, data, ele, damage, flag, nk.Contains("IgnoreDefCard"), nk.Contains("IgnoreElement"),
            nk.Contains("IgnoreLongCard"));
        // pc_skillatk_bonus / pc_sub_skillatk_bonus (battle.cpp:6644-6648), before the element
        if (src.Player is { } miscSd && ThirdJobExtras.SkillAtkBonus(miscSd, skillId) is var miscI and not 0) damage += damage * miscI / 100;
        if (target.Player is { } miscTsd && ThirdJobExtras.SubSkillAtkBonus(miscTsd, skillId) is var miscSub and not 0) damage -= damage * miscSub / 100;
        if (!nk.Contains("IgnoreElement"))
            damage = WeaponAttack.AttrFix(data, rnd, damage, ele, target.DefElement, target.ElementLevel, 0, src.Unit?.Sc, target.Unit?.Sc, target.Unit);
        if (damage < 0) damage = 0;
        else if (damage != 0 && (ThirdJobGapSkills.InfiniteDefenseUnit(target.Unit) || NpcStatusSkills.Invincible(target.Unit))) damage = 1; // Plant damage, SC_INVINCIBLE (battle.cpp:6654-6658, 2910-2912)

        // battle_apply_div_fix
        if (damage != 0)
        {
            if (div < 0) damage /= -div; else damage *= div; // DAMAGE_DIV_FIX
            if (damage < div && (data.Battle.Get("skill_min_damage", 2 | 4) & flag) != 0) damage = div;
        }
        else if (div < 0) div *= -1;

        switch (skillId)
        {
            case RaFiringTrap:
            case RaIceboundTrap:
            case RaClusterBomb:
                if (skillId != RaClusterBomb && damage == 1) break;
                damage += WeaponAttack.Calc(src, target, data, rnd, skillId, lv, mflag).Total;
                break;
        }

        damage = MagicAttack.CalcDamage(src, target, data, damage, div, flag, ref dmgLv, skillId, element: ele);
        damage = WoeBattle.GvgDamage(src.Unit, target.Unit, damage, skillId, flag, data); // battle.cpp:6688-6689 (Battle/WoeBattle.cs)
        if (SkillDamageAdjust.Rate(src.Unit, target.Unit, skillId, data) is var sdRate and not 0) damage += damage * sdRate / 100; // battle.cpp:6693-6695
        damage = ItemDefense.Absorb(target, damage, 0).Damage1; // battle_absorb_damage (battle.cpp:6697)
        return new SkillDamage(damage, 0, DamageType.Normal, dmgLv, div, amotion, dmotion, flag) { Blewcount = blewcount };
    }

    /// <summary>battle_get_misc_element: weapon / endowed elements become neutral for misc attacks.</summary>
    private static int MiscElement(SkillData? sk, int lv, IBattleRandom rnd)
    {
        var element = sk?.GetElement(lv) ?? 0;
        if (element is -1 or -2) element = 0; // ELE_WEAPON / ELE_ENDOWED -> ELE_NEUTRAL
        else if (element == -3) element = rnd.Next(AttrFixDb.EleAll); // ELE_RANDOM
        return element;
    }

    /// <summary>battle_range_type.</summary>
    private static int RangeType(BattleUnit src, BattleUnit target, SkillData? sk, int lv, GameData data)
    {
        if (sk is null) return BfShort;
        if (sk.Inf2.Contains("IsTrap")) return BfShort;
        var byDistance = data.Battle.Get("skillrange_by_distance", ~(int)BlType.Pc);
        if (byDistance != 0 && (byDistance & (int)src.Type) != 0)
            return Combat.CheckDistance(src.Unit, target.Unit, 3) ? BfShort : BfLong;
        return SkillTree.Range2(src.Unit, sk, lv, data) < 4 ? BfShort : BfLong;
    }
}
