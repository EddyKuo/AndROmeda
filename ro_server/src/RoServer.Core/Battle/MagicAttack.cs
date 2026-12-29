// Magic skill damage and the heal amount, Renewal. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/battle.cpp battle_calc_magic_attack 5801-6290, battle_get_magic_element 3502-3540,
//     battle_apply_div_fix 4243-4253, battle_status_block_damage 1440-1490 (Safety Wall / Pneuma only);
//   src/map/skill.cpp skill_calc_heal 403-640 (default branch);
//   src/map/status.cpp status_base_matk_min / _max 2559-2591.
// The item bonus parts (cardfix, ignore_mdef) are in Battle/MagicCardFix.cs, bNoMagicDamage and battle_absorb_damage in Battle/ItemDefense.cs.
// Left out: AG_TWOHANDSTAFF, insignias, Recognized Spell, GvG / BG rates,
// skill-specific damage formulas other than AL_HEAL, AB_HIGHNESSHEAL,
// ALL_RESURRECTION and CR_GRANDCROSS / NPC_GRANDDARKNESS (battle.cpp:6172-6204, 6244-6257), the heal bonuses from second-job and later skills and statuses, Critical Wound.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class MagicAttack
{
    /// <summary>APPLY_CARDFIX_RE(damage, magic_atk_ele[ele] + magic_atk_ele[ELE_ALL]) (battle.cpp:816, 843).</summary>
    public static long MagicAtkEleFix(BonusState b, int ele, long damage)
    {
        if (damage == 0 || ele < 0 || ele >= BonusDims.EleAll) return damage;
        var fix = b.MagicAtkEle[ele] + b.MagicAtkEle[BonusDims.EleAll];
        return damage - damage * (100 - Math.Max(0, 100 + fix)) / 100;
    }

    /// <summary>battle_calc_magic_attack.</summary>
    // Ported from rathena src/map/battle.cpp:5801-6290 (commit 1c33058), GPL-3.0
    public static SkillDamage Calc(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, int mflag)
    {
        var sk = data.Skills.Get(skillId);
        var s = src.Status;
        var t = target.Status;
        var div = sk?.GetNum(lv) ?? 1;
        var amotion = sk is not null && (sk.Inf & 0x02) != 0 ? 0 : s.Amotion;
        var flag = BfMagic | BfSkill;
        var dmgLv = DamageLevel.Def;
        var imdef = sk?.Nk.Contains("IgnoreDefense") ?? false;
        var ele = WarlockSkills.Element(skillId, mflag, MagicElement(src, sk, lv, rnd)); // modifyElement (Hell Inferno)
        ele = ExpandedJobHooks.MagicElement(skillId, mflag, ele); // modifyElement (SS_ANKOKURYUUAKUMU)
        ele = ExpandedJobHooks.Element(src.Unit, skillId, ele); // modifyElement (the Hyun Rok colours, Catnip Meteor)
        ele = SorcererSkills.Element(src, skillId, ele); // modifyElement (Psychic Wave under a spirit's option)
        ele = MinstrelSkills.Element(src, skillId, ele); // modifyElement (Reverberation, Sound Blend: the arrow's element)
        ele = ImperialGuardSkills.Element(src, skillId, ele); // modifyElement (Imperial Pressure under Guard Stance)
        ele = CardinalSkills.Element(src, skillId, ele); // modifyElement (Divinus Flos under SC_ANCILLA)
        ele = NinjaGunHooks.MagicElement(src.Unit, skillId, sk, lv, ele); // KO_KAIHOU, ten charms (battle.cpp:3510-3511)
        flag |= RangeType(src, target, sk, lv, data);
        var impl = SkillImpls.Get(skillId);
        var blewcount = (sk?.GetBlewCount(lv) ?? 0) + SkillItemBonus.Blow(src.Player, skillId); // battle.cpp:5855-5858
        var dmotion = t.Dmotion;
        if (impl is not null) // Update Damage data based on skill (5863-5866)
        {
            var dd = new DamageData { Div = div, Blewcount = blewcount, Flag = flag, MiscFlag = mflag, Amotion = amotion, Dmotion = dmotion };
            impl.ModifyDamageData(dd, src, target, lv);
            (div, blewcount, flag, amotion, dmotion) = (dd.Div, dd.Blewcount, dd.Flag, dd.Amotion, dd.Dmotion);
        }
        long damage = 1;
        var infdef = WeaponAttack.IsInfiniteDefense(target, flag); // battle.cpp:5869: plants (MD_IGNOREMAGIC) and the like stay at 1 a hit
        if (!infdef)
        {
            var skillratio = 100 + MagicCardFix.SkillRatioBonus(src); // + sd->bonus.skill_ratio (battle.cpp:5873-5874)
            var hasSkillratio = false;
            damage = 0;
            switch (skillId)
            {
                case SkillIds.AL_HEAL:
                case SkillIds.PR_BENEDICTIO:
                case SkillIds.PR_SANCTUARY:
                case ArchBishopSkills.AB_HIGHNESSHEAL:
                    damage = Heal(src, target, data, rnd, skillId, lv, heal: false);
                    break;
                case NpcAttackSkills.NPC_DARKBREATH or NpcAttackSkills.NPC_EARTHQUAKE: // battle.cpp:5927-5963 (Skills/NpcAttackSkills.cs)
                    damage = NpcAttackSkills.MagicBase(src, target, data, rnd, skillId, lv, mflag)!.Value;
                    break;
                case MonsterUnitSkills.NPC_ICEMINE or MonsterUnitSkills.NPC_FLAMECROSS: // battle.cpp:5964-5967
                    damage = MonsterUnitSkills.MagicBase(src, skillId, lv)!.Value;
                    break;
                case SkillIds.PR_ASPERSIO:
                    damage = 40; // battle.cpp:5897-5899
                    break;
                case Skills.ProfessorSkills.PF_SOULBURN:
                    damage = Skills.ProfessorSkills.SoulBurnDamage(target); // battle.cpp:5930-5932
                    break;
                case SkillIds.ALL_RESURRECTION:
                case SkillIds.PR_TURNUNDEAD:
                {
                    var i = 10 * lv + s.Luk + s.Int + src.Level + 300 - 300 * Combat.Hp(target.Unit) / Math.Max(1, Combat.MaxHp(target.Unit));
                    if (i > 700) i = 700;
                    if (rnd.Next(1000) < i && (target.Mode & 0x4000000u) == 0) // MD_STATUSIMMUNE
                        damage = Combat.Hp(target.Unit);
                    else
                    {
                        damage += s.MatkMax > s.MatkMin ? s.MatkMin + rnd.Next(s.MatkMax - s.MatkMin) : s.MatkMin;
                        damage = damage * lv / 100;
                    }
                    break;
                }
                default:
                    damage += s.MatkMax > s.MatkMin ? s.MatkMin + rnd.Next(s.MatkMax - s.MatkMin) : s.MatkMin;
                    if (sk is not null && sk.Nk.Contains("SplashSplit") && mflag > 0) damage /= mflag;
                    impl?.CalculateSkillRatio(src, target, lv, ref skillratio, mflag);
                    if (src.Unit is { } iu) skillratio += SorcererSkills.InsigniaMagic(iu.Sc, ele);
                    hasSkillratio = true;
                    if (skillId == SkillIds.WZ_FIREPILLAR) damage += 100 + 50 * lv; // battle.cpp:5999-6000 MATK_ADD
                    break;
            }
            // RENEWAL: battle_calc_cardfix BF_MAGIC before S.MATK and the skill ratio (battle.cpp:6004-6006):
            // the attacker's magic_add* and magic_atk_ele, the target's elemental debuffs and sub* bonuses (Battle/MagicCardFix.cs)
            damage = MagicCardFix.Calc(src, target, data, ele, damage, flag, sk?.Nk.Contains("IgnoreAtkCard") ?? false,
                sk?.Nk.Contains("IgnoreDefCard") ?? false, sk?.Nk.Contains("IgnoreElement") ?? false);
            // Additional damage from a two-handed staff, after the cards and before S.MATK (battle.cpp:6008-6012)
            if (src.Player is { } staffSd && staffSd.Status.Weapon == Primitives.WeaponType.W2hStaff && SkillTree.Check(staffSd, 5228) is var ths and > 0) // AG_TWOHANDSTAFF
                damage += damage * ths / 100;
            if (hasSkillratio)
            {
                if (src.Type == BlType.Pc && s.Smatk > 0) damage += damage * s.Smatk / 100;
                damage = damage * skillratio / 100;
            }
            if (target.Player is { } magicTsd && ThirdJobExtras.SubSkillAtkBonus(magicTsd, skillId) is var subI and not 0)
                damage -= damage * subI / 100; // pc_sub_skillatk_bonus (battle.cpp:6039-6040)
            // RENEWAL MRES
            if (damage != 0 && t.Mres > 0)
            {
                var mres = (short)t.Mres;
                // % MRES ignored: race bonuses and SC_A_VITA, capped (battle.cpp:6050-6066)
                var ignoreMres = Math.Min(CardinalSkills.IgnoreMres(src, target.Race), data.Battle.Get("max_res_mres_ignored", 50));
                mres = (short)(mres - ignoreMres * mres / 100.0);
                damage -= (long)((float)(mres / (mres + 400.0)) * 80.0 / 100.0 * damage);
            }
            if (!imdef && MagicCardFix.IgnoresMdef(src, target)) imdef = true; // bIgnoreMdefEle / bIgnoreMdefRace (battle.cpp:6030-6035)
            if (!imdef)
            {
                var mdef = t.Mdef;
                var mdef2 = t.Mdef2;
                // bonuses ignoring MDEF (battle.cpp:6072-6095): SC_EXPIATIO and the ignore_mdef_by_* item bonuses
                var im = Math.Clamp(Skills.ArchBishopSkills.ExpiatioIgnore(src.Unit) + MagicCardFix.IgnoreMdefRate(src, target), 0, 100);
                if (im > 0) mdef = (int)(float)(mdef - mdef * im / 100.0);
                if (mdef < 0) mdef = 0; // negative eMDEF is treated as 0 on official
                damage = damage * (1000 + mdef) / (1000 + mdef * 10) - mdef2;
            }
            // pc_skillatk_bonus and the statuses added to its ratio, after the MDEF reduction (battle.cpp:6118-6165)
            if (ThirdJobExtras.MagicSkillAtkRate(src.Unit, skillId) is var skillAtkI and not 0)
                damage = (long)(damage + damage * skillAtkI / 100.0);
            if (skillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS)
            {
                // battle.cpp:6172-6204 (RENEWAL): ((ATK + MATK) / 2) * ratio - (DEF + soft DEF) - (MDEF + soft MDEF)
                damage = (WeaponAttack.GrandCrossAtk(src, target, data, rnd, skillId, lv, mflag) + damage) / 2;
                skillratio += 40 * lv;
                damage = damage * skillratio / 100;
                damage = WeaponAttack.SimpleDefense(src, target, data, rnd, skillId, lv, mflag, damage);
                damage -= t.Mdef + t.Mdef2;
            }
            if (damage < 1) damage = 1;
            else damage += ElementalSkills.BoltBonus(src, skillId); // the spirits' options on bolts and walls (battle.cpp:6214-6234)
            if (sk is null || !sk.Nk.Contains("IgnoreElement"))
            {
                var preAttr = damage;
                damage = WeaponAttack.AttrFix(data, rnd, damage, ele, target.DefElement, target.ElementLevel, 0, src.Unit?.Sc, target.Unit?.Sc, target.Unit);
                damage += SorcererSkills.CrystalizeMagic(target.Unit?.Sc, ele, preAttr); // SC_CRYSTALIZE under wind magic (battle.cpp:650-657)
            }
            if (skillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS) // battle.cpp:6244-6257
            {
                if (src.Unit is not null && src.Unit == target.Unit)
                    damage = src.Type == BlType.Pc ? damage / 2 : 0; // on self: halved (monsters take none)
                else
                    damage = WeaponAttack.AttrFix(data, rnd, damage, ele, target.DefElement, target.ElementLevel, 0, src.Unit?.Sc, target.Unit?.Sc); // a second time
            }
        }
        // battle_apply_div_fix
        if (damage != 0)
        {
            if (div < 0) { div *= -1; damage /= div; }
            damage *= div;
            if (damage < div && (data.Battle.Get("skill_min_damage", 2 | 4) & flag) != 0) damage = div;
        }
        else if (div < 0) div *= -1;
        // battle_calc_damage
        damage = CalcDamage(src, target, data, damage, div, flag, ref dmgLv, skillId, lv, ele);
        damage = WoeBattle.GvgDamage(src.Unit, target.Unit, damage, skillId, flag, data); // battle.cpp:6268-6269 (Battle/WoeBattle.cs)
        if (SkillDamageAdjust.Rate(src.Unit, target.Unit, skillId, data) is var sdRate and not 0) damage += damage * sdRate / 100; // MATK_ADDRATE (battle.cpp:6273-6275)
        damage = ItemDefense.Absorb(target, damage, 0).Damage1; // battle_absorb_damage (battle.cpp:6277)
        return new SkillDamage(damage, 0, DamageType.Normal, dmgLv, div, amotion, dmotion, flag) { Blewcount = blewcount };
    }

    /// <summary>battle_calc_damage for magic and misc: DamageTaken and the Safety Wall / Pneuma blocks.</summary>
    // Ported from rathena src/map/battle.cpp:1668-2065 (commit 1c33058), GPL-3.0
    internal static long CalcDamage(BattleUnit src, BattleUnit target, GameData data, long damage, int div, int flag, ref DamageLevel dmgLv,
        int skillId = 0, int skillLv = 0, int element = -1)
    {
        if (damage == 0) return 0;
        damage = ItemDefense.NoDamage(target, damage, flag); // bNoMagicDamage / bNoMiscDamage (battle.cpp:1685-1699)
        if (damage == 0) return 0;
        var smd = data.Battle.Get("skill_min_damage", 2 | 4);
        if (smd != 0 && damage > 0 && damage < div && (((flag & 1) != 0 && (smd & 1) != 0) || ((flag & 2) != 0 && (smd & 2) != 0) || ((flag & 4) != 0 && (smd & 4) != 0)))
            damage = div;
        damage = StatusDamage.Increase(src, target, damage, skillId, flag); // tsc damage increasing effects (Lex Aeterna)
        if (target.Type == BlType.Mob && target.DamageTaken != 100) damage = Math.Max(damage * target.DamageTaken / 100, 1);
        // battle_status_block_damage: Kyrie Eleison, Safety Wall and Pneuma (Battle/StatusDamage.cs)
        if (target.Unit is { } blockTarget && StatusDamage.Block(blockTarget, flag, ref damage, skillId, src.Unit, skillLv, element))
        {
            dmgLv = DamageLevel.Block;
            return 0;
        }
        if (damage > 0 && target.Unit is { } brTarget && Skills.NpcStatusSkills.Barrier(brTarget)) return div; // SC_BARRIER (battle.cpp:1729-1730)
        if (target.Unit is { } reduceTarget) damage = StatusDamage.Reduce(reduceTarget, flag, damage, skillId, src.Unit); // tsc reductions (Steel Body)
        damage = ThirdJobHooks2.SourceDamage(src.Unit, damage, flag, null); // SC_UNLIMITEDHUMMINGVOICE on the attacker (battle.cpp:2010-2011)
        Skills.ThirdJobHooks2.OnDamage(target.Unit, skillId > 0 && data.Skills.Get(skillId)?.GetElement(1) is int ele and >= 0 ? ele : src.Status.Rhw.Ele, flag); // Mado heat (battle.cpp:2033-2035)
        return damage;
    }

    private static int RangeType(BattleUnit src, BattleUnit target, SkillData? sk, int lv, GameData data)
    {
        if (sk is null) return BfShort;
        if (sk.Inf2.Contains("IsTrap")) return BfShort;
        var byDistance = data.Battle.Get("skillrange_by_distance", ~(int)BlType.Pc);
        if (byDistance != 0 && (byDistance & (int)src.Type) != 0)
            return Combat.CheckDistance(src.Unit, target.Unit, 3) ? BfShort : BfLong;
        return SkillTree.Range2(src.Unit, sk, lv, data) < 4 ? BfShort : BfLong;
    }

    /// <summary>battle_get_magic_element: the skill's element (ELE_WEAPON / ELE_ENDOWED use the weapon's, ELE_RANDOM rolls).</summary>
    // Ported from rathena src/map/battle.cpp:3502-3540 (commit 1c33058), GPL-3.0
    private static int MagicElement(BattleUnit src, SkillData? sk, int lv, IBattleRandom rnd)
    {
        var element = sk?.GetElement(lv) ?? 0;
        if (element == -1) element = src.Status.Rhw.Ele;      // ELE_WEAPON
        else if (element == -2) element = src.Unit is { } endowed ? StatusChangeCalc.AttackElement(endowed.Sc, 0) : 0; // ELE_ENDOWED: status_get_attack_sc_element, not the weapon's
        else if (element == -3) element = rnd.Next(AttrFixDb.EleAll);
        return element;
    }

    /// <summary>status_base_matk_min / _max (Renewal).</summary>
    private static (int Min, int Max) BaseMatk(BattleUnit u)
    {
        var s = u.Status;
        if (u.Type == BlType.Pc)
        {
            var v = s.Int + s.Int / 2 + s.Dex / 5 + s.Luk / 3 + u.Level / 4 + 5 * s.Spl; // status.cpp:2571, 2590
            return (v, v);
        }
        // status.cpp:2567-2568 / 2586-2587 from the current stats (status_get_homint etc.: the stat + the level stat
        // weight); not status->matk_min, so HOMSET_SAME_MATK (hom_setting 0x20) does not make the heal fixed
        if (u.Type == BlType.Hom && u.Unit is Units.Homunculus hd)
        {
            int i = s.Int + hd.StatWeight, d = s.Dex + hd.StatWeight, l = s.Luk + hd.StatWeight;
            return (i + u.Level + (i + d) / 5, i + u.Level + (l + i + d) / 3);
        }
        if (u.Type == BlType.Hom) return (s.MatkMin, s.MatkMax);
        return (s.Int + u.Level + s.Rhw.Matk * 70 / 100, s.Int + u.Level + s.Rhw.Matk * 130 / 100);
    }

    /// <summary>skill_calc_heal, Renewal: ((BaseLv + INT) / 5 * 30) * lv / 10 * modifiers + MATK.</summary>
    // Ported from rathena src/map/skill.cpp:403-640 (commit 1c33058), GPL-3.0
    private const int NoRecoverState = 627; // SC_NORECOVER_STATE

    public static int Heal(BattleUnit src, BattleUnit? target, GameData data, IBattleRandom rnd, int skillId, int lv, bool heal)
    {
        var s = src.Status;
        int hp;
        if (skillId == SkillIds.PR_SANCTUARY) hp = lv > 6 ? 777 : lv * 100; // skill.cpp:539-541
        else if (skillId == ArchBishopSkills.AB_HIGHNESSHEAL) hp = (s.Int + src.Level) / 5 * 30; // skill.cpp:545-547 (RENEWAL)
        else if (MonsterUnitSkills.HealBase(skillId, lv) is { } evilHeal) hp = evilHeal; // NPC_EVILLAND (skill.cpp:542-544)
        else if (CardinalSkills.HealBase(src, skillId) is { } cdHeal) hp = cdHeal; // CD_MEDIALE_VOTUM, CD_DILECTIO_HEAL (skill.cpp:562-568)
        else if (SoulAsceticSkills.HealBase(src, skillId, lv) is { } soaHeal) hp = soaHeal; // SOA_TALISMAN_OF_PROTECTION (skill.cpp:572-574)
        else
        {
            var maxHealLv = data.Battle.Get("max_heal_lv", 11);
            if (lv >= maxHealLv) return data.Battle.Get("max_heal", 9999);
            hp = (src.Level + s.Int) / 5 * 30 * lv / 10;
        }
        var hpBonus = 0;
        if (src.Player is { } healer) // skill.cpp:626-638: 2 % and 3 % a level
            hpBonus += 2 * SkillTree.Check(healer, 5075) + 3 * SkillTree.Check(healer, 5077); // NV_BREAKTHROUGH, NV_TRANSCENDENCE
        if (skillId is not (MonsterUnitSkills.NPC_EVILLAND or SkillIds.BA_APPLEIDUN))
            hpBonus += target?.Unit?.Sc.Get(StatusChange.ScIncHealRate)?.Val1 ?? 0; // SC_INCHEALRATE (skill.cpp:671-675)
        if ((!heal || target?.Type == BlType.Mer) && skillId != MonsterUnitSkills.NPC_EVILLAND) hp /= 2; // skill.cpp:607-608
        if (src.Type == BlType.Pc || target?.Player is not null)
            hpBonus += SkillItemBonus.HealRate(data, src.Player, target?.Player, skillId); // bHealPower, bHealPower2, bSkillHeal(2) (skill.cpp:641-655)
        hpBonus += ArchBishopSkills.HealBonus(src.Unit, target?.Unit, skillId); // SC_OFFERTORIUM, SC_ANCILLA (skill.cpp:655-680)
        hpBonus += CardinalSkills.HealBonus(src, skillId); // HP_MEDITATIO, SC_OFFERTORIUM, SC_MEDIALE for the CD_ heals
        hpBonus += HighPriestSkills.HealBonus(src, target, skillId); // HP_MEDITATIO (skill.cpp:549-550, 590-597), SC_ASSUMPTIO (685-688)
        hpBonus += SummonerSkills.HealBonus(src.Unit); // SU_POWEROFSEA (skill.cpp:610-621, RENEWAL)
        if (hpBonus != 0 && skillId != SoulAsceticSkills.SOA_TALISMAN_OF_PROTECTION) hp += hp * hpBonus / 100; // skill.cpp:693
        // MATK part (item and skill MATK bonuses are not applied); Sanctuary has none (skill.cpp:698-703)
        if (skillId is not (SkillIds.PR_SANCTUARY or MonsterUnitSkills.NPC_EVILLAND)) // skill.cpp:698-703
        {
            var (min, max) = BaseMatk(src);
            if (s.Rhw.Matk > 0)
            {
                var wMatk = s.Rhw.Matk;
                var variance = wMatk * s.Rhw.WeaponLevel / 10;
                min += wMatk - variance;
                max += wMatk + variance;
            }
            if (src.Unit?.Sc.Has(WarlockSc.RecognizedSpell) == true) min = max; // skill.cpp:718-719
            if (src.Type == BlType.Pc && s.Rhw.Overrefine > 0)
            {
                min++;
                max += s.Rhw.Overrefine - 1;
            }
            hp += max > min ? min + rnd.Next(max - min) : min;
        }
        // Global multipliers are applied after the MATK (skill.cpp:732-765, RENEWAL)
        double globalBonus = 1;
        var tsc = target?.Unit?.Sc;
        if (tsc is { Empty: false } && skillId is not (MonsterUnitSkills.NPC_EVILLAND or SkillIds.BA_APPLEIDUN)
            && tsc.Get(SorcererSc.WaterInsignia) is { Val1: 2 })
            globalBonus *= 1.1f;
        if (skillId == ArchBishopSkills.AB_HIGHNESSHEAL) globalBonus *= 2 + 0.3f * (lv - 1); // skill.cpp:741-742
        else globalBonus *= CardinalSkills.HealGlobal(skillId, lv); // CD_DILECTIO_HEAL (skill.cpp:743-744)
        if (heal && tsc is { Empty: false }) // skill.cpp:747-763
        {
            var penalty = 0;
            if (tsc.Get(NpcSc.CriticalWound) is { } cw) penalty += cw.Val2;
            if (tsc.Get(GuillotineCrossSkills.ScDeathHurt) is { Val3: 1 }) penalty += 20;
            if (tsc.Has(NoRecoverState)) penalty = 100;
            penalty = (byte)penalty; // uint8
            if (penalty > 0) globalBonus *= (100 - Math.Clamp(penalty, 1, 100)) / 100f;
        }
        hp = (int)(hp * globalBonus);
        if (src.Type == BlType.Pc && s.Hplus > 0 && skillId != SoulAsceticSkills.SOA_TALISMAN_OF_PROTECTION) hp += hp * s.Hplus / 100; // skill.cpp:771
        return heal ? Math.Max(1, hp) : hp;
    }
}
