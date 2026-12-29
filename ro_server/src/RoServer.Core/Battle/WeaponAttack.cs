// Normal attack and weapon skill damage, Renewal. Ported from rathena
// src/map/battle.cpp battle_calc_weapon_attack 5387-5792 and the helpers it calls
// (commit 1c33058), GPL-3.0. Each function below names its source lines.
//
// Not ported (each is zero or a no-op for a normal attack without skills,
// status changes or item/card bonuses, unless noted):
//  - status changes on either side (sc/tsc treated as allocated but empty):
//    SC_* branches in every helper, battle_attack_sc_bonus (battle_absorb_damage: Battle/ItemDefense.cs),
//    battle_do_reflect, battle_status_block_damage, SC_REJECTSWORD/POISONREACT/
//    CRESCENTELBOW in final_atk_modifiers;
//  - item/card bonuses not ported yet (docs/4-status/42-coverage/425-server-item-bonus-coverage.md lists them all):
//    return damage (battle_calc_return_damage),
//    battle_calc_cardfix_debuff (SC); race2 (t_race2/s_race2) is MagicCardFix.Race2;
//    item bonuses that are ported (M2-2, from StatusData.Bonus): battle_calc_cardfix BF_WEAPON
//    769-1124 (attacker 940-1068, target 1070-1124), its Renewal call sites 5492-5518 and
//    5749-5757, percentAtk (atk_rate) 3940-3943, crit_atk_rate / non_crit_atk_rate /
//    short_attack_atk_rate / long_attack_atk_rate 5541-5560, ignore_def_by_race/class 4734-4741 and
//    the ignore_def_ele/race/class bitmasks of attack_ignores_def 3361-3371;
//  - skills (M6 ports skill_id != 0 for Novice and first jobs: the ratio and hit rate of the skill's
//    SkillImpl, NK flags, skill elements and divs, AL_DEMONBANE / SM_SWORD / SM_TWOHAND / TF_POISON
//    masteries, AC_VULTURE hit; Skills/SkillAttack.cs): still missing are
//    SC_ENCHANTARMS (no script or skill of our rathena starts it), SC_CHANGE's MATK in the base damage,
//    SC_GVG_GIANT, Madogear overheat;
//  - map rules: GvG / Battleground damage (battle_calc_gvg_damage/bg_damage), pk_mode,
//    ksprotection, Maelstrom cells, the Emperium branch of battle_calc_attack_plant;
//  - status_get_def's cast-time DEF reduction (ud->skilltimer), riding size changes.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Battle;

public static class WeaponAttack
{
    // map.hpp
    private const long MapIdThief = 0x06, MapIdKagerouOboro = 0x109; // JOBL_2_1 | 9
    // mmo.hpp e_mode
    private const uint MdIgnoreMelee = 0x10000, MdIgnoreMagic = 0x20000, MdIgnoreRanged = 0x40000, MdIgnoreMisc = 0x100000;

    /// <summary>struct Damage while it is being built (battle.hpp:85-107), Renewal parts included.</summary>
    private sealed class Wd
    {
        public long Damage, Damage2;
        public long StatusAtk, StatusAtk2, WeaponAtk, WeaponAtk2, EquipAtk, EquipAtk2, MasteryAtk, MasteryAtk2, PercentAtk, PercentAtk2;
        public DamageType Type = DamageType.Normal;
        public DamageLevel DmgLv = DamageLevel.Def;
        public int Div = 1, Amotion, Dmotion, Flag, Blewcount;
    }

    private sealed class Ctx(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId = 0, int skillLv = 0, int mflag = 0)
    {
        /// <summary>wd.miscflag (battle_calc_attack flag &amp; 0xFFF): Magnum Break and Fire Ball pass the distance.</summary>
        public readonly int MiscFlag = mflag;
        public readonly BattleUnit Src = src, Target = target;
        // Skill attacks (M6-1, skills agent): skill_id / skill_lv and the skill's database row and class
        public readonly int SkillId = skillId, SkillLv = skillLv;
        public readonly SkillData? Skill = skillId != 0 ? data.Skills.Get(skillId) : null;
        public readonly Skills.SkillImpl? Impl = skillId != 0 ? Skills.SkillImpls.Get(skillId) : null;
        public Units.Player? Pc => Src.Player;
        public int CheckSkill(int id) => Pc is { } p ? Skills.SkillTree.Check(p, id) : 0;
        public readonly StatusData S = src.Status, T = target.Status;
        public readonly GameData Data = data;
        public readonly IBattleRandom Rnd = rnd;
        public readonly BattleConfig Conf = data.Battle;
        public bool Sd => Src.Type == BlType.Pc;
        public bool Tsd => Target.Type == BlType.Pc;
        public int Cfg(string key, int rathenaDefault) => Conf.Get(key, rathenaDefault);
    }

    /// <summary>battle_calc_weapon_attack(src, target, 0, 0, 0) for a normal attack.</summary>
    // Ported from rathena src/map/battle.cpp:5387-5792 (commit 1c33058), GPL-3.0
    public static Damage Calc(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd) =>
        Calc(src, target, data, rnd, 0, 0);

    /// <summary>battle_calc_weapon_attack(src, target, skill_id, skill_lv, 0) (M6-1: weapon skills).</summary>
    public static Damage Calc(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int skillLv, int mflag = 0)
    {
        var c = new Ctx(src, target, data, rnd, skillId, skillLv, mflag);
        var wd = InitializeWeaponData(c);
        // Update Damage data based on skill (5407-5410)
        if (c.Impl is { } dimpl)
        {
            var dd = new Skills.DamageData { Div = wd.Div, Blewcount = wd.Blewcount, Flag = wd.Flag, MiscFlag = mflag, Amotion = wd.Amotion, Dmotion = wd.Dmotion };
            dimpl.ModifyDamageData(dd, src, target, skillLv);
            (wd.Div, wd.Blewcount, wd.Flag, wd.Amotion, wd.Dmotion) = (dd.Div, dd.Blewcount, dd.Flag, dd.Amotion, dd.Dmotion);
        }

        var rightElement = WeaponElement(c, left: false);
        var leftElement = WeaponElement(c, left: true);

        // Lucky Dodge (5423-5430), normal attacks only
        if ((skillId == 0 || skillId == Skills.PaladinSkills.PA_SACRIFICE) && c.T.Flee2 != 0 && rnd.Next(1000) < c.T.Flee2)
        {
            wd.Type = DamageType.LuckyDodge;
            wd.DmgLv = DamageLevel.Lucky;
            if (wd.Div < 0) wd.Div *= -1;
            return Result(wd);
        }

        // battle_calc_multi_attack (4267-4342): only skills, bonuses and status changes trigger it; SC_FEARBREEZE (4276-4310)
        if (skillId == 0 && c.Sd && Skills.RangerSkills.FearBreezeDiv(src.Unit, c.S.WeaponType1, rnd) is var fdiv and > 1)
        {
            wd.Div = fdiv;
            wd.Type = DamageType.MultiHit;
        }

        // TF_DOUBLE with a dagger, a granted TF_DOUBLE (pc_checkskill_flag above SKILL_FLAG_PERMANENT: a card, a copied skill) with
        // any weapon, and the bDoubleRate bonus (battle.cpp:4314-4330); SC_KAGEMUSYA is in NinjaGunHooks.MultiAttack
        if (skillId == 0 && c.Sd && wd.Div == 1 && src.Unit?.Sc.Has(Skills.KagerouOboroSc.Kagemusya) != true)
        {
            var dlv = c.CheckSkill(Skills.SkillIds.TF_DOUBLE);
            var doubleRate = c.S.Bonus.DoubleRate;
            var granted = c.Pc is { } dp && dp.SkillState.Temporary.ContainsKey(Skills.SkillIds.TF_DOUBLE);
            if ((dlv > 0 && c.S.WeaponType1 == 1 /* W_DAGGER */) || ((doubleRate > 0 || granted) && c.S.WeaponType1 != 0 /* W_FIST: fails bare-handed */))
            {
                // success chance is not added, the higher one is used
                if (rnd.Next(100) < Math.Max(7 * dlv, doubleRate))
                {
                    wd.Div = data.Skills.Get(Skills.SkillIds.TF_DOUBLE)?.GetNum(dlv > 0 ? dlv : 1) ?? 2;
                    wd.Type = DamageType.MultiHit;
                }
            }
        }

        if (skillId == 0 && c.Sd && wd.Div == 1 && Skills.NinjaGunHooks.MultiAttack(src.Unit, target.Unit, rnd) is var ngDiv and > 1)
        {
            wd.Div = ngDiv; // SC_KAGEMUSYA, GS_CHAINACTION / SC_E_CHAIN (battle.cpp:4314-4340)
            wd.Type = DamageType.MultiHit;
        }

        // crits always hit (5435-5445); PACKETVER >= 20161207: a critical double attack has its own type
        if (IsCriticalFirstCall(c, wd))
            wd.Type = wd.Type == DamageType.MultiHit ? DamageType.MultiHitCritical : DamageType.Critical;

        var infdef = false;
        if (!IsHitting(c, wd))
            wd.DmgLv = DamageLevel.Flee;
        else if (!(infdef = IsInfiniteDefense(c.Target, wd.Flag)))
        {
            SkillBaseDamage(c, wd);
            if (c.SkillId == Skills.HighWizardSkills.HW_MAGICCRASHER) // RENEWAL: MATK onto Magic Crasher's weapon ATK (battle.cpp:5471-5479)
            {
                var mc = Skills.HighWizardSkills.MagicCrasherAtk(c.S, c.Rnd);
                wd.WeaponAtk += mc;
                if (IsLeftHanded(c)) wd.WeaponAtk2 += mc;
            }

            // In Renewal only the weapon and equip ATK get the attacker's cardfix (5492-5500)
            if (c.Sd)
            {
                wd.WeaponAtk += CardFix(c, wd.WeaponAtk, 2, wd.Flag, false, rightElement, leftElement);
                wd.EquipAtk += CardFix(c, wd.EquipAtk, 2, wd.Flag, false, rightElement, leftElement);
                if (IsLeftHanded(c))
                {
                    wd.WeaponAtk2 += CardFix(c, wd.WeaponAtk2, 3, wd.Flag, false, rightElement, leftElement);
                    wd.EquipAtk2 += CardFix(c, wd.EquipAtk2, 3, wd.Flag, false, rightElement, leftElement);
                }
            }
            // Card fix for the target (5503-5518)
            if (c.Tsd)
            {
                wd.StatusAtk += CardFix(c, wd.StatusAtk, 0, wd.Flag, true, rightElement, leftElement);
                wd.WeaponAtk += CardFix(c, wd.WeaponAtk, 0, wd.Flag, false, rightElement, leftElement);
                wd.EquipAtk += CardFix(c, wd.EquipAtk, 0, wd.Flag, false, rightElement, leftElement);
                wd.MasteryAtk += CardFix(c, wd.MasteryAtk, 0, wd.Flag, true, rightElement, leftElement);
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += CardFix(c, wd.StatusAtk2, 1, wd.Flag, true, rightElement, leftElement);
                    wd.WeaponAtk2 += CardFix(c, wd.WeaponAtk2, 1, wd.Flag, false, rightElement, leftElement);
                    wd.EquipAtk2 += CardFix(c, wd.EquipAtk2, 1, wd.Flag, false, rightElement, leftElement);
                    wd.MasteryAtk2 += CardFix(c, wd.MasteryAtk2, 1, wd.Flag, true, rightElement, leftElement);
                }
            }
            EquipAtkStatuses(c, wd);
            // battle_attack_sc_bonus (5521): the Assassin and Crusader links (battle.cpp:4576-4584)
            if (c.Src.Unit?.Sc.Get(Skills.TaekwonSc.Spirit) is { } slink)
            {
                if (c.SkillId == Skills.SkillIds.AS_SONICBLOW && slink.Val2 == Skills.SoulLinkerSkills.SL_ASSASIN)
                    SkillAtkAddRate(c, wd, c.Src.Unit.Map is { World: { } sw } sm && WoeBattle.FlagGvg2(sw, sm.Name) ? 25 : 100);
                else if (c.SkillId == Skills.SkillIds.CR_SHIELDBOOMERANG && slink.Val2 == Skills.SoulLinkerSkills.SL_CRUSADER)
                    SkillAtkAddRate(c, wd, 100);
            }
            // battle_attack_sc_bonus (5521): SC_EDP (RENEWAL, battle.cpp:4587-4605, ATK_RATE on weapon and equip ATK)
            if (Skills.AssassinCrossSkills.EdpRate(c.Src.Unit, c.SkillId) is var edp and > 0)
            {
                wd.WeaponAtk = wd.WeaponAtk * edp / 100; wd.WeaponAtk2 = wd.WeaponAtk2 * edp / 100;
                wd.EquipAtk = wd.EquipAtk * edp / 100; wd.EquipAtk2 = wd.EquipAtk2 * edp / 100;
            }
            // battle_attack_sc_bonus (5521): SC_ZENKAI +200 equip ATK with a weapon of its element (RENEWAL, battle.cpp:4618-4623)
            if (Skills.NinjaGunHooks.EquipAtkAdd(c.Src.Unit, c.S.Rhw.Ele) is var zenkai and not 0)
            {
                wd.EquipAtk += zenkai;
                if (IsLeftHanded(c)) wd.EquipAtk2 += zenkai;
            }
            // battle_attack_sc_bonus (5521): SC_UNLIMIT on ranged weapon hits (battle.cpp:4638-4648, RE_ALLATK_ADDRATE)
            if (Skills.WindhawkSkills.UnlimitRate(c.Src.Unit, c.SkillId, wd.Flag) is var unlimit and not 0)
            {
                wd.StatusAtk += wd.StatusAtk * unlimit / 100; wd.WeaponAtk += wd.WeaponAtk * unlimit / 100;
                wd.EquipAtk += wd.EquipAtk * unlimit / 100; wd.MasteryAtk += wd.MasteryAtk * unlimit / 100;
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += wd.StatusAtk2 * unlimit / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * unlimit / 100;
                    wd.EquipAtk2 += wd.EquipAtk2 * unlimit / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * unlimit / 100;
                }
            }
            // battle_attack_sc_bonus (5521): SC_HEAT_BARREL (battle.cpp:4650-4653, RE_ALLATK_ADDRATE)
            if (Skills.NinjaGunHooks.AtkRate(c.Src.Unit) is var hbRate and not 0)
            {
                wd.StatusAtk += wd.StatusAtk * hbRate / 100; wd.WeaponAtk += wd.WeaponAtk * hbRate / 100;
                wd.EquipAtk += wd.EquipAtk * hbRate / 100; wd.MasteryAtk += wd.MasteryAtk * hbRate / 100;
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += wd.StatusAtk2 * hbRate / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * hbRate / 100;
                    wd.EquipAtk2 += wd.EquipAtk2 * hbRate / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * hbRate / 100;
                }
            }
            // battle_attack_sc_bonus (5521): SC_EXEEDBREAK on a normal attack (battle.cpp:4666-4669, RE_ALLATK_ADDRATE)
            if (Skills.ThirdJobHooks2.AtkScBonusRate(c.Src.Unit, c.SkillId) is var scRate and not 0)
            {
                wd.StatusAtk += wd.StatusAtk * scRate / 100; wd.WeaponAtk += wd.WeaponAtk * scRate / 100;
                wd.EquipAtk += wd.EquipAtk * scRate / 100; wd.MasteryAtk += wd.MasteryAtk * scRate / 100;
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += wd.StatusAtk2 * scRate / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * scRate / 100;
                    wd.EquipAtk2 += wd.EquipAtk2 * scRate / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * scRate / 100;
                }
            }
            // battle_attack_sc_bonus (5521): SU_POWEROFLIFE on long-range hits (battle.cpp:4680-4686)
            if (c.Sd) SkillAtkAddRate(c, wd, Skills.SummonerSkills.LifeAtkRate(c.Pc, wd.Flag, BfLong, BfMagic));
            // battle_attack_sc_bonus (5521): SG_SUN_ANGER / SG_MOON_ANGER / SG_STAR_ANGER (battle.cpp:4675-4710)
            if (c.Pc is { } angry && c.Target.Unit is { } hated)
                SkillAtkAddRate(c, wd, Skills.TaekwonSkills.AngerRate(angry, hated, c.S.Str, c.S.Dex, c.S.Luk));
            // battle_attack_sc_bonus (5521): SC_PYREXIA of the Guillotine Cross on a normal attack (battle.cpp:4671-4674)
            if (Skills.GuillotineCrossSkills.PyrexiaRate(c.Src.Unit, c.SkillId) is var pyRate and not 0)
            {
                wd.StatusAtk += wd.StatusAtk * pyRate / 100; wd.WeaponAtk += wd.WeaponAtk * pyRate / 100;
                wd.EquipAtk += wd.EquipAtk * pyRate / 100; wd.MasteryAtk += wd.MasteryAtk * pyRate / 100;
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += wd.StatusAtk2 * pyRate / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * pyRate / 100;
                    wd.EquipAtk2 += wd.EquipAtk2 * pyRate / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * pyRate / 100;
                }
            }
            // battle_attack_sc_bonus (5521): SC_HIDDEN_CARD on ranged hits (battle.cpp:4677-4678, RE_ALLATK_ADDRATE)
            if (Skills.ExpandedJobHooks.AtkScBonusRate(c.Src.Unit, wd.Flag) is var hcRate and not 0)
            {
                wd.StatusAtk += wd.StatusAtk * hcRate / 100; wd.WeaponAtk += wd.WeaponAtk * hcRate / 100;
                wd.EquipAtk += wd.EquipAtk * hcRate / 100; wd.MasteryAtk += wd.MasteryAtk * hcRate / 100;
                if (IsLeftHanded(c))
                {
                    wd.StatusAtk2 += wd.StatusAtk2 * hcRate / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * hcRate / 100;
                    wd.EquipAtk2 += wd.EquipAtk2 * hcRate / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * hcRate / 100;
                }
            }
            // battle_attack_sc_bonus (5521): SC_EQC (ATK_ADDRATE on damage and equip ATK) and a homunculus's SC_STYLE_CHANGE
            // (ATK_ADD spheres * 3 on damage, RE_ALLATK_ADD) (battle.cpp:4624-4636)
            if (Skills.HomunSSkills.EqcAtkRate(c.Src.Unit) is var eqcRate and not 0)
            {
                wd.Damage += wd.Damage * eqcRate / 100; wd.EquipAtk += wd.EquipAtk * eqcRate / 100;
                if (IsLeftHanded(c)) { wd.Damage2 += wd.Damage2 * eqcRate / 100; wd.EquipAtk2 += wd.EquipAtk2 * eqcRate / 100; }
            }
            if (Skills.HomunSSkills.StyleAtk(c.Src.Unit) is var styleAtk and not 0)
            {
                wd.Damage += styleAtk; wd.StatusAtk += styleAtk; wd.WeaponAtk += styleAtk; wd.EquipAtk += styleAtk; wd.MasteryAtk += styleAtk;
                if (IsLeftHanded(c))
                {
                    wd.Damage2 += styleAtk; wd.StatusAtk2 += styleAtk; wd.WeaponAtk2 += styleAtk; wd.EquipAtk2 += styleAtk; wd.MasteryAtk2 += styleAtk;
                }
            }
            if (c.Sd)
            {
                // 5523-5560
                wd.Damage = wd.StatusAtk + wd.WeaponAtk + wd.EquipAtk + wd.PercentAtk;
                if (IsLeftHanded(c)) wd.Damage2 = wd.StatusAtk2 + wd.WeaponAtk2 + wd.EquipAtk2 + wd.PercentAtk2;
                // P.ATK (5529-5535)
                var patk = Skills.DragonKnightSkills.NoPatk(c.Src, c.SkillId) ? 0 : c.S.Patk; // Dragon Breath needs DK_DRAGONIC_AURA (5531)
                wd.Damage = wd.Damage * (100 + patk) / 100;
                if (IsLeftHanded(c)) wd.Damage2 = wd.Damage2 * (100 + patk) / 100;
                // MasteryATK (5537-5541)
                wd.Damage += wd.MasteryAtk;
                if (IsLeftHanded(c)) wd.Damage2 += wd.MasteryAtk2;
                var b = c.S.Bonus;
                // CritAtkRate modifier: half of it for a skill (5541-5553)
                if (wd.Type is DamageType.Critical or DamageType.MultiHitCritical)
                {
                    var per = c.SkillId > 0 ? 200 : 100;
                    wd.Damage += (long)MathF.Floor((float)(wd.Damage * b.CritAtkRate / per));
                    if (IsLeftHanded(c)) wd.Damage2 += (long)MathF.Floor((float)(wd.Damage2 * b.CritAtkRate / per));
                }
                else if (c.Skill?.Inf2.Contains("IgnoreNonCritAtkBonus") != true) AtkAddRate(c, wd, b.NonCritAtkRate); // 5554-5556
                if ((wd.Flag & BfShort) != 0) AtkAddRate(c, wd, b.ShortAttackAtkRate);
                // the long range bonus is not for the Warg's bites (5560)
                if ((wd.Flag & BfLong) != 0 && c.SkillId is not (Skills.RangerSkills.RA_WUGBITE or Skills.RangerSkills.RA_WUGSTRIKE)) AtkAddRate(c, wd, b.LongAttackAtkRate);
            }

            // Skill ratio (5563)
            AtkRate(c, wd, SkillRatio(c, wd));
            // battle_calc_skill_constant_addition (5566, 4485-4500): only the ported skills
            var constant = ConstantAddition(c);
            wd.Damage += constant;
            if (IsLeftHanded(c)) wd.Damage2 += constant;
            if (c.Sd) AtkAddRate(c, wd, Skills.AssassinCrossSkills.KatarRate(c.Src)); // ASC_KATAR (battle.cpp:5572-5578)

            ResReduction(c, wd);

            if (wd.Damage + wd.Damage2 != 0)
            {
                // attack_ignores_def (5620): the ignore_def_ele/race/class bonuses and SC_FUSION
                if (!IgnoresDef(c, left: true) || !IgnoresDef(c, left: false))
                    DefenseReduction(c, wd);
                PostDefense(c, wd);
            }
            // pc_skillatk_bonus / pc_sub_skillatk_bonus (5630-5639): only for skills, also on the RE ATK parts
            if (c.Src.Player is { } skSd && skillId != 0 && Skills.ThirdJobExtras.SkillAtkBonus(skSd, skillId) is var skI and not 0)
                SkillAtkAddRate(c, wd, skI);
            if (c.Target.Player is { } skTsd && Skills.ThirdJobExtras.SubSkillAtkBonus(skTsd, skillId) is var subI and not 0)
                SkillAtkAddRate(c, wd, -subI);
        }

        ElementDamage(c, wd, rightElement, leftElement);

        // Renewal critical bonus (5645-5658)
        if (wd.Type is DamageType.Critical or DamageType.MultiHitCritical)
        {
            if (c.Sd)
            {
                wd.Damage = (long)MathF.Floor((float)(wd.Damage * (1.4f + 0.01f * c.S.Crate)));
                if (IsLeftHanded(c)) wd.Damage2 = (long)MathF.Floor((float)(wd.Damage2 * (1.4f + 0.01f * c.S.Crate)));
            }
            else
                wd.Damage = (long)MathF.Floor((float)(wd.Damage * 1.4f));
            if (c.Tsd && c.T.Bonus.CritDefRate != 0) AtkAddRate(c, wd, -c.T.Bonus.CritDefRate); // bCritDefRate (battle.cpp:5654-5655)
        }

        // battle.cpp:5659-5700: skill damage added after the critical bonus (LG_SHIELDPRESS)
        if (!infdef && Skills.ThirdJobHooks2.AfterCritAdd(c.Src, c.Target, c.SkillId, c.SkillLv) is var crAdd and not 0)
        {
            wd.Damage += crAdd;
            if (IsLeftHanded(c)) wd.Damage2 += crAdd;
        }
        if (!infdef && Skills.ThirdJobExtras.AfterCritAdd(c.Src, c.Target, c.SkillId, c.SkillLv, c.MiscFlag) is var xcrAdd and not 0)
        {
            wd.Damage += xcrAdd; // SR_TIGERCANNON, SR_GATEOFHELL (battle.cpp:5677-5693)
            if (IsLeftHanded(c)) wd.Damage2 += xcrAdd;
        }
        if (!infdef && Skills.HomunSSkills.AfterCritAdd(c.Src, c.SkillId, c.SkillLv) is var hcrAdd and not 0)
        {
            wd.Damage += hcrAdd; // MH_TINDER_BREAKER, MH_CBC, MH_EQC (battle.cpp:5695-5703)
            if (IsLeftHanded(c)) wd.Damage2 += hcrAdd;
        }
        if (c.SkillId == Units.MobSkills.NPC_MAXPAIN_ATK && Units.MobSkills.MaxPainDamage(c.Src.Unit, c.SkillLv) is { } maxPain)
            wd.Damage = maxPain; // the stored hit (battle.cpp:5704-5716)

        // In Renewal the target's cardfix only for non-player attackers (5749-5757)
        if (c.Tsd && !c.Sd)
        {
            wd.Damage += CardFix(c, wd.Damage, 0, wd.Flag, false, rightElement, leftElement);
            if (IsLeftHanded(c)) wd.Damage2 += CardFix(c, wd.Damage2, 1, wd.Flag, false, rightElement, leftElement);
        }

        if (infdef)
        {
            AttackPlant(c, wd);
            return Result(wd);
        }

        ApplyDivFix(c, wd);
        LeftRightHands(c, wd);
        GvgBg(c, wd);
        // battle_calc_weapon_final_atk_modifiers (5166-5267): status changes and battle_skill_damage only.
        if (skillId == 0 && wd.DmgLv > DamageLevel.Block && Skills.ThirdJobExtras.NormalAttackAdd(c.Src, c.Target, c.Rnd) is var nAdd and > 0)
        {
            wd.Damage += nAdd; // SC_ENCHANTBLADE (battle.cpp:5240-5252)
            if (IsLeftHanded(c)) wd.Damage2 += nAdd;
        }
        Skills.RangerSkills.EndCamouflageOnAttack(src.Unit, skillId); // battle.cpp:5253-5254
        if (SkillDamageAdjust.Rate(src.Unit, c.Target.Unit, skillId, c.Data) is var sdRate and not 0)
        {
            wd.Damage += wd.Damage * sdRate / 100; // battle_skill_damage, ATK_ADDRATE (battle.cpp:5264-5266)
            wd.Damage2 += wd.Damage2 * sdRate / 100;
        }
        (wd.Damage, wd.Damage2) = ItemDefense.Absorb(c.Target, wd.Damage, wd.Damage2); // battle_absorb_damage (battle.cpp:5787)
        return Result(wd);
    }

    private static Damage Result(Wd wd) => new(wd.Damage, wd.Damage2, wd.Type, wd.DmgLv, wd.Div, wd.Amotion, wd.Dmotion)
    {
        Flag = wd.Flag, Blewcount = wd.Blewcount,
    };

    // Ported from rathena src/map/battle.cpp:5277-5323 (commit 1c33058), GPL-3.0
    private static Wd InitializeWeaponData(Ctx c)
    {
        var wd = new Wd { Div = 1, Amotion = c.S.Amotion, Dmotion = c.T.Dmotion };
        wd.Blewcount = Skills.SkillItemBonus.Blow(c.Pc, c.SkillId); // battle_blewcount_bonus (battle.cpp:5308-5309)
        if (c.Skill is { } sk)
        {
            wd.Div = sk.GetNum(c.SkillLv);
            wd.Blewcount += sk.GetBlewCount(c.SkillLv);
            if ((sk.Inf & 0x02) != 0) wd.Amotion = 0; // INF_GROUND_SKILL
            wd.Flag = BfWeapon | BfSkill | RangeType(c, sk);
            return wd;
        }
        wd.Flag = BfWeapon | BfNormal;
        wd.Flag |= IsSkillUsingArrow(c) || Skills.SummonerSkills.LongNormalAttack(c.Src.Unit) ? BfLong : BfShort; // SC_SOULATTACK (battle.cpp:5316-5317)
        return wd;
    }

    /// <summary>
    /// is_skill_using_arrow. sd->state.arrow_atk of a normal attack is the bow or gun (battle.cpp:7163), of a skill whether it takes
    /// ammunition (skill.cpp:8246, 8345), whatever is in the hand: a shuriken adds its ATK, Bowling Bash with a bow does not.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:2925-2958 (commit 1c33058), GPL-3.0
    private static bool IsSkillUsingArrow(Ctx c)
    {
        if (c.Sd)
        {
            if (c.Skill is not { } sk) return c.S.Weapon == WBow || (c.S.Weapon >= WRevolver && c.S.Weapon <= WGrenade);
            if (sk.Require.Ammo.Count > 0 || c.Pc?.SkillState.ArrowAtk == true) return true;
        }
        else if (c.Skill?.Require.Ammo.Count > 0 || c.S.Rhw.Range > 3) return true;
        return c.SkillId is 121 /* HT_FREEZINGTRAP */ or 1009 /* HT_PHANTASMIC */ or Skills.GunslingerSkills.GS_GROUNDDRIFT
            or 5487 /* SS_KUNAIKUSSETSU */ or 5486 /* SS_KUNAIKAITEN */;
    }

    // Ported from rathena src/map/battle.cpp:2968-2977 (commit 1c33058), GPL-3.0
    private static bool IsRightHanded(Ctx c) => !(c.Sd && c.S.WeaponType1 == WFist && c.S.WeaponType2 != WFist);

    // Ported from rathena src/map/battle.cpp:2987-3007 (commit 1c33058), GPL-3.0
    private static bool IsLeftHanded(Ctx c)
    {
        if (c.Sd)
        {
            if (c.S.WeaponType1 == WFist && c.S.WeaponType2 != WFist) return true;
            if (c.S.Weapon == WKatar) return true;
        }
        return c.S.Lhw.Atk != 0;
    }

    /// <summary>battle_get_weapon_element: the weapon's element, or the ammunition's where the attack uses it.</summary>
    // Ported from rathena src/map/battle.cpp:3460-3500 (commit 1c33058), GPL-3.0
    private static int WeaponElement(Ctx c, bool left)
    {
        if (c.SkillId != 0 && Skills.ThirdJobHooks2.Element(c.Src, c.SkillId) is var me and >= 0) return me; // modifyElement (Arm Cannon, Hesperus Lit)
        if (Skills.HomunSSkills.Element(c.Src.Unit, c.SkillId, c.Rnd) is var hfe and >= 0) return hfe; // SC_GOLDENE_FERSE (battle.cpp:3486-3487), MH_STAHL_HORN
        if (c.SkillId != 0 && Skills.ThirdJobExtras.Element(c.Src, c.SkillId) is { } xe) return xe; // modifyElement (Dragon Breath)
        if (c.SkillId != 0 && Skills.ExpandedJobHooks.Element(c.Src.Unit, c.SkillId) is var ne and >= 0) return ne; // modifyElement (the Night Watch grenades)
        if (c.SkillId == Skills.StarEmperorSkills.SJ_PROMINENCEKICK) return 3; // modifyElement: ELE_FIRE on every hit (prominencekick.cpp)
        if (Skills.NinjaGunHooks.WeaponElement(c.Src.Unit, c.Skill, c.SkillLv) is { } ce) return ce; // ten charms (battle.cpp:3478-3479), Howling Mine
        if (c.Skill is { } sk)
        {
            var element = sk.GetElement(c.SkillLv);
            // ELE_WEAPON -1, ELE_ENDOWED -2 (status_get_attack_sc_element: only the endowing status), ELE_RANDOM -3
            if (element == -3) return c.Rnd.Next(AttrFixDb.EleAll);
            if (element == -2) return c.Src.Unit is { } eu ? Math.Max(0, StatusChangeCalc.AttackElement(eu.Sc, EleNeutral)) : EleNeutral;
            if (element >= 0) return element;
        }
        // the ammunition's element, for a weapon that is no bow or gun (theirs is in rhw.ele, pc.cpp SP_ATKELE) (battle.cpp:3480-3481)
        if (!left && c.Sd && c.S.Bonus.ArrowEle != 0 && IsSkillUsingArrow(c)) return c.S.Bonus.ArrowEle;
        return left ? c.S.Lhw.Ele : c.S.Rhw.Ele;
    }

    /// <summary>battle_range_type: BF_SHORT or BF_LONG for a skill.</summary>
    // Ported from rathena src/map/battle.cpp:2671-2746 (commit 1c33058), GPL-3.0
    private static int RangeType(Ctx c, SkillData sk)
    {
        if (sk.Inf2.Contains("IsTrap")) return BfShort;
        // When monsters use Arrow Shower or Bomb, it is always short range (battle.cpp:2678-2683)
        if (sk.Id is Skills.SkillIds.AC_SHOWER or Skills.SkillIds.AM_DEMONSTRATION && c.Src.Type == BlType.Mob) return BfShort;
        if (sk.Id == Skills.SkillIds.KN_BRANDISHSPEAR) return BfLong; // Renewal: ranged physical damage (battle.cpp:2684-2698)
        if (Skills.ThirdJobExtras.ShortRangeSkill(sk.Id) || Skills.AbyssChaserSkills.ShortRangeSkill(sk.Id)) return BfShort; // ABC_UNLUCKY_RUSH, ABC_CHASING_BREAK (2705-2706) // GC_CROSSIMPACT, DK_SERVANT_W_PHANTOM ... (battle.cpp:2699-2711)
        if (Skills.ExpandedJobHooks.ShortRange(sk.Id) || Skills.SkyEmperorSkills.ShortRange(sk.Id)) return BfShort; // SS_SHIMIRU (battle.cpp:2710), SKE_STAR_LIGHT_KICK (2711)
        if (Skills.ExpandedJobHooks.LongRange(sk.Id)) return BfLong; // NW_THE_VIGILANTE_AT_NIGHT, the kunai skills (battle.cpp:2693-2696)
        if (Skills.ThirdJobExtras.LongRangeSkill(sk.Id) || Skills.ThirdJobExtras.LongRangeSkill(c.Src, sk.Id) || Skills.ThirdJobHooks2.LongRangeSkill(sk.Id)) return BfLong; // + BO_ACIDIFIED_ZONE_*_ATK (2689-2692) // SR_RAMPAGEBLASTER (battle.cpp:2688), DK_HACKANDSLASHER (2722-2731)
        var byDistance = c.Cfg("skillrange_by_distance", ~(int)BlType.Pc);
        if (byDistance != 0 && (byDistance & (int)c.Src.Type) != 0)
            return Combat.CheckDistance(c.Src.Unit, c.Target.Unit, 3) ? BfShort : BfLong;
        return Skills.SkillTree.Range2(c.Src.Unit, sk, c.SkillLv, c.Data) < 4 ? BfShort : BfLong;
    }

    /// <summary>is_attack_critical with first_call = true.</summary>
    // Ported from rathena src/map/battle.cpp:3017-3155 (commit 1c33058), GPL-3.0
    private static bool IsCriticalFirstCall(Ctx c, Wd wd)
    {
        if (Skills.ThirdJobHooks2.AlwaysCritical(c.SkillId)) return true; // LG_PINPOINTATTACK (battle.cpp:3022)
        if (Skills.NpcAttackSkills.AlwaysCritical(c.SkillId)) return true; // NPC_CRITICALSLASH (battle.cpp:3022)
        if (c.Skill is { } sk && !sk.Nk.Contains("Critical")) return false;
        if (c.S.Cri == 0) return false;
        if (wd.Type == DamageType.MultiHit) // Chain Action and Double Attack only when their own flags allow a critical (3035-3041)
        {
            if (c.CheckSkill(Skills.GunslingerSkills.GS_CHAINACTION) > 0 && c.Data.Skills.Get(Skills.GunslingerSkills.GS_CHAINACTION)?.Nk.Contains("Critical") != true) return false;
            if (c.CheckSkill(Skills.SkillIds.TF_DOUBLE) > 0 && c.Data.Skills.Get(Skills.SkillIds.TF_DOUBLE)?.Nk.Contains("Critical") != true) return false;
        }
        var cri = (short)c.S.Cri;
        if (c.Sd) // bCriticalAddRace, and the ammo's bCritical / bCriticalLong on normal ranged attacks (battle.cpp:3048-3054)
        {
            var b = c.S.Bonus;
            var race = c.Target.Race is >= 0 and < BonusDims.RcMax ? c.Target.Race : 0;
            cri = (short)(cri + b.CritAddRace[race] + b.CritAddRace[BonusDims.RcAll]);
            if (c.SkillId == 0 && IsSkillUsingArrow(c)) cri = (short)(cri + b.ArrowCri + b.CriticalRangeAtk);
        }
        cri = (short)(cri + 100 * Skills.RangerSkills.CamouflageSeconds(c.Src.Unit)); // SC_CAMOUFLAGE (battle.cpp:3056-3057)
        // the official *2 only applies when players crit; a mob hitting a player uses 3
        cri = (short)(cri - c.T.Luk * ((!c.Sd && c.Tsd) ? 3 : 2));
        if (c.Target.Unit?.Sc.Has(Sc.Sleep) == true) cri *= 2;
        var src = c.Src.Unit;
        if (Skills.WindhawkSkills.NoCritical(src, c.SkillId)) return false; // WH_GALESTORM needs SC_CALAMITYGALE (battle.cpp:3106-3108)
        if (Skills.SkyEmperorSkills.NoCritical(src, c.SkillId)) return false; // SKE_NOON_BLAST, SKE_SUNSET_BLAST (battle.cpp:3127-3147)
        if (Skills.ExpandedJobHooks.NoCritical(c.Src.Player, c.SkillId)) return false; // the Night Watch guns (battle.cpp:3110-3119)
        if (Skills.SpiritHandlerSkills.NoCritical(src, c.SkillId)) return false; // SH_CHUL_HO_SONIC_CLAW (battle.cpp:3121-3125)
        if (Skills.ShadowCrossSkills.Critical(c.SkillId, c.Src.Player, cri) is not { } skillCri) return false; // battle.cpp:3091-3104
        cri = (short)skillCri;
        cri = (short)(cri + Skills.SniperSkills.CriticalBonus(c.SkillId)); // SN_SHARPSHOOTING (battle.cpp:3080-3085)
        if (c.SkillId == Skills.NinjaSkills.NJ_KIRIKAGE) cri = (short)(cri + 250 + 50 * c.SkillLv); // battle.cpp:3088-3090
        var autoCounter = false;
        switch (c.SkillId)
        {
            case 0:
                if (src?.Sc.Has(Sc.AutoCounter) != true) break;
                // clif_specialeffect(src, EF_AUTOCOUNTER, AREA) is not sent
                if (src.Map is { } smap) StatusChange.End(smap, src, Sc.AutoCounter);
                autoCounter = true;
                break;
            case Skills.SkillIds.KN_AUTOCOUNTER:
                autoCounter = true;
                break;
        }
        if (autoCounter)
        {
            var type = c.Cfg("auto_counter_type", 15);
            if (type != 0 && (type & (int)c.Src.Type) != 0) return true;
            cri *= 2;
        }
        if (c.Tsd && c.T.Bonus.CriticalDef != 0) cri = (short)(cri * (100 - c.T.Bonus.CriticalDef) / 100); // bCriticalDef (battle.cpp:3150-3151)
        return c.Rnd.Next(1000) < cri;
    }

    private static bool IsCritical(Wd wd) => wd.Type is DamageType.Critical or DamageType.MultiHitCritical;

    /// <summary>is_attack_hitting with first_call = true.</summary>
    // Ported from rathena src/map/battle.cpp:3228-3318 (commit 1c33058), GPL-3.0
    private static bool IsHitting(Ctx c, Wd wd)
    {
        if (IsCritical(wd)) return true;
        if (c.Sd && c.S.Bonus.PerfectHit > 0 && c.Rnd.Next(100) < c.S.Bonus.PerfectHit) return true; // battle.cpp:3242-3243
        if (c.Src.Unit?.Sc.Has(Skills.TaekwonSc.Fusion) == true) return true; // SC_FUSION (battle.cpp:3244-3245)
        if (c.SkillId is 141 /* AS_SPLASHER */ or 2481 /* GN_SPORE_EXPLOSION */ && c.MiscFlag == 0) return true; // battle.cpp:3246-3247
        if (c.SkillId == Skills.SkillIds.CR_SHIELDBOOMERANG && c.Src.Unit is { } sbu
            && Skills.SoulLinkerSkills.HasSpirit(sbu, Skills.SoulLinkerSkills.SL_CRUSADER)) return true; // battle.cpp:3248-3249
        if (c.Target.Unit?.Sc.Opt1 is { } opt1 && opt1 != 0 && opt1 != 6 && opt1 != 7) return true; // OPT1_STONEWAIT 6, OPT1_BURNING 7
        if (c.Skill is { } sk && sk.Nk.Contains("IgnoreFlee")) return true;
        if (Skills.ThirdJobHooks2.ForceMiss(c.Target.Unit, wd.Flag)) return false; // SC_NEUTRALBARRIER (battle.cpp:3255-3256)

        var flee = (short)c.T.Flee;
        short hitrate = 0; // RENEWAL default hitrate

        var agiType = c.Cfg("agi_penalty_type", 1);
        if (agiType != 0 && (c.Cfg("agi_penalty_target", (int)BlType.Pc) & (int)c.Target.Type) != 0)
        {
            var attackerCount = (byte)c.Target.TargetedCount;
            var count = c.Cfg("agi_penalty_count", 3);
            var num = c.Cfg("agi_penalty_num", 10);
            if (attackerCount >= count)
            {
                if (agiType == 1)
                    flee = (short)(flee * (100 - (attackerCount - (count - 1)) * num) / 100);
                else
                    flee = (short)(flee - (attackerCount - (count - 1)) * num);
                if (flee < 1) flee = 1;
            }
        }

        hitrate = (short)(hitrate + c.S.Hit - flee);
        hitrate = (short)(hitrate - Skills.ProfessorSkills.FogHitPenalty(c.Target.Unit, wd.Flag, c.SkillId)); // SC_FOGWALL (battle.cpp:3280-3282)
        if (c.Sd && IsSkillUsingArrow(c)) hitrate = (short)(hitrate + c.S.Bonus.ArrowHit); // the ammo's bHit (battle.cpp:3284-3285)
        if (c.Sd) hitrate = (short)(hitrate + c.CheckSkill(Skills.SkillIds.AC_VULTURE)); // Renewal: hidden Vulture's Eye hit
        if (c.Impl is { } impl)
        {
            int h = hitrate;
            impl.ModifyHitRate(c.Src, c.Target, c.SkillLv, ref h);
            hitrate = (short)h;
        }
        else if (c.SkillId == 0 && c.Sd && wd.Type == DamageType.MultiHit && wd.Div == 2) // +1 hit a level on a double attack (3297-3298)
            hitrate = (short)(hitrate + c.CheckSkill(Skills.SkillIds.TF_DOUBLE));
        if (c.Sd) // battle.cpp:3300-3310
        {
            if (c.CheckSkill(Skills.SkillIds.BS_WEAPONRESEARCH) is var wr and > 0) hitrate = (short)(hitrate + hitrate * (2 * wr) / 100);
            if (c.S.Weapon is WDagger or W1hSword) hitrate = (short)(hitrate + 3 * c.CheckSkill(GnTrainingSword));
        }

        hitrate = (short)CapValue(hitrate, c.Cfg("min_hitrate", 5), c.Cfg("max_hitrate", 100));
        if (c.SkillId == Skills.PaladinSkills.PA_SHIELDCHAIN) hitrate += 20; // Rapid Smiting gives a flat +20 hit after the hitrate was capped (battle.cpp:3314-3315)
        return c.Rnd.Next(100) < hitrate;
    }

    /// <summary>common/cbasetypes.hpp cap_value.</summary>
    private static long CapValue(long a, long min, long max) => a >= max ? max : a <= min ? min : a;

    // Ported from rathena src/map/battle.cpp:2890-2915 (commit 1c33058), GPL-3.0
    internal static bool IsInfiniteDefense(BattleUnit target, int flag)
    {
        if (Skills.ThirdJobGapSkills.InfiniteDefenseUnit(target.Unit)) return true; // BL_SKILL Reverberation / Netherworld
        if (Skills.NpcStatusSkills.Invincible(target.Unit)) return true; // SC_INVINCIBLE (battle.cpp:2910-2912)
        if ((target.Mode & MdIgnoreMelee) != 0 && (flag & (BfWeapon | BfShort)) == (BfWeapon | BfShort)) return true;
        if ((target.Mode & MdIgnoreMagic) != 0 && (flag & BfMagic) != 0) return true;
        if ((target.Mode & MdIgnoreRanged) != 0 && (flag & (BfWeapon | BfLong)) == (BfWeapon | BfLong)) return true;
        if ((target.Mode & MdIgnoreMisc) != 0 && (flag & BfMisc) != 0) return true;
        return false;
    }

    /// <summary>battle_calc_skill_base_damage: the shield skills and the default branch.</summary>
    // Ported from rathena src/map/battle.cpp:3963-3972, 4056-4077, 4135-4235 (commit 1c33058), GPL-3.0
    private static void SkillBaseDamage(Ctx c, Wd wd)
    {
        if (Skills.ThirdJobExtras.SkillBaseDamage(c.Src, c.SkillId, c.SkillLv) is { } xAdd) // RK_DRAGONBREATH(_WATER) (battle.cpp:4078-4097)
        {
            wd.Damage += xAdd;
            wd.WeaponAtk += xAdd;
            if (IsLeftHanded(c)) { wd.Damage2 += xAdd; wd.WeaponAtk2 += xAdd; }
            wd.Flag |= Skills.ThirdJobExtras.SkillBaseFlag(c.SkillId);
            return;
        }
        if (Skills.ThirdJobHooks2.SkillBaseDamage(c.Src, c.Target, c.SkillId, c.SkillLv) is { } sdAdd) // NC_SELFDESTRUCTION (battle.cpp:4100-4110)
        {
            wd.Damage += sdAdd;
            wd.WeaponAtk += sdAdd;
            if (IsLeftHanded(c)) { wd.Damage2 += sdAdd; wd.WeaponAtk2 += sdAdd; }
            return;
        }
        if (c.SkillId == Skills.PaladinSkills.PA_SACRIFICE) // battle.cpp:3978-3984
        {
            wd.Damage = Skills.PaladinSkills.SacrificeBase(c.S);
            wd.Damage2 = 0;
            wd.WeaponAtk = wd.Damage;
            wd.WeaponAtk2 = 0;
            return;
        }
        if (c.SkillId == Units.HomunSkillTree.HFLI_SBR44) // battle.cpp:4130-4133
        {
            wd.Damage = Skills.HomunBasicSkills.Sbr44.BaseDamage(c.Src.Unit);
            return;
        }
        if (c.SkillId is Skills.LordKnightSkills.LK_SPIRALPIERCE or Skills.LordKnightSkills.ML_SPIRALPIERCE) // battle.cpp:3987-4020 (RENEWAL)
        {
            if (c.Pc is { } spd)
            {
                DamageParts(c, wd);
                // Officially statusAtk + weaponAtk + equipAtk make base attack: all into equip attack
                wd.EquipAtk += wd.StatusAtk + wd.WeaponAtk;
                wd.EquipAtk2 += wd.StatusAtk2 + wd.WeaponAtk2;
                wd.StatusAtk = wd.StatusAtk2 = wd.WeaponAtk = wd.WeaponAtk2 = 0;
                wd.EquipAtk += Skills.LordKnightSkills.WeaponWeight(c.Data, spd) / 10; // Add weight
                var sizeFix = c.Target.Size switch { 0 => 130, 1 => 115, _ => 100 }; // Small 130%, Medium 115%, Large 100%
                wd.EquipAtk = wd.EquipAtk * 70 / 100 * sizeFix / 100; // 70% damage modifier on base attack + weight
                if (IsLeftHanded(c)) wd.EquipAtk2 = wd.EquipAtk2 * 70 / 100 * sizeFix / 100;
            }
            else wd.Damage = BaseDamage(c, c.S.Rhw, false); // Monsters have no weight and use ATK instead
            return;
        }
        if (Skills.NinjaGunHooks.SkillBaseDamage(c.Src, c.SkillId, c.SkillLv) is { } kAdd) // KO_HAPPOKUNAI (battle.cpp:4112-4128)
        {
            wd.Damage += kAdd;
            wd.WeaponAtk += kAdd;
            if (IsLeftHanded(c)) { wd.Damage2 += kAdd; wd.WeaponAtk2 += kAdd; }
            return;
        }
        if (c.SkillId is Skills.SkillIds.CR_SHIELDBOOMERANG or 480 /* PA_SHIELDCHAIN */) // battle.cpp:4056-4077
        {
            wd.Damage = c.S.Batk;
            if (c.Pc is { } sd)
            {
                // Base damage of shield skills is [batk + 4*refine + weight]; in RENEWAL only the weapon ATK part is
                // kept, since the player's damage is rebuilt from the ATK parts (5523-5525)
                var shield = sd.Inventory.FirstOrDefault(i => (i.Equip & (uint)Data.EquipPos.HandL) != 0);
                if (shield is not null && c.Data.Items.Get(shield.NameId) is { Type: Data.ItemType.Armor } d)
                {
                    var add = 4 * shield.Refine + d.Weight / 10;
                    wd.Damage += add;
                    wd.WeaponAtk += add;
                }
            }
            else wd.Damage += c.S.Rhw.Atk2;
            return;
        }
        var crit = IsCritical(wd); // BDMG_CRIT; SC_CHANGE (BDMG_MAGIC) not ported
        if (c.Sd)
            DamageParts(c, wd);
        else
        {
            // battle.cpp:4173-4174: Sharpshooting just ignores DEF/FLEE but damage is like a normal attack
            if (c.SkillId is Skills.SniperSkills.SN_SHARPSHOOTING or Skills.MercenarySkills.MA_SHARPSHOOTING) crit = false;
            wd.Damage = BaseDamage(c, c.S.Rhw, crit);
            if (IsLeftHanded(c)) wd.Damage2 = BaseDamage(c, c.S.Lhw, crit);
        }
        // NK_SPLASHSPLIT does not apply here.
        if (c.Sd) SkillAtkAddRate(c, wd, Skills.TaekwonSkills.PowerRate(c.Pc)); // TK_POWER, RENEWAL (battle.cpp:4216-4222)
    }

    // Ported from rathena src/map/battle.cpp:3889-3952 (commit 1c33058), GPL-3.0
    private static void DamageParts(Ctx c, Wd wd)
    {
        var rightElement = WeaponElement(c, left: false);
        var leftElement = WeaponElement(c, left: true);
        int defEle = c.Target.DefElement, eleLv = c.Target.ElementLevel;

        wd.StatusAtk += c.S.Batk;
        wd.StatusAtk2 += c.S.Batk;

        // status atk is considered neutral on normal attacks, but Mild Wind gives it the weapon's element too (3901-3909)
        var mild = c.Src.Unit?.Sc.Has(Skills.TaekwonSc.SevenWind) == true;
        wd.StatusAtk = AttrFix(c.Data, c.Rnd, wd.StatusAtk, mild ? c.S.Rhw.Ele : EleNeutral, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);
        wd.StatusAtk2 = AttrFix(c.Data, c.Rnd, wd.StatusAtk2, mild ? c.S.Lhw.Ele : EleNeutral, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);

        // Right-hand status attack is doubled after elemental adjustments
        wd.StatusAtk *= 2;

        var critical = IsCritical(wd);
        wd.WeaponAtk += BaseWeaponAttack(c, c.S.Rhw, left: false, critical);
        wd.WeaponAtk2 += BaseWeaponAttack(c, c.S.Lhw, left: true, critical);

        // Weapon ATK gain bonus from SC_SUB_WEAPONPROPERTY here (+x% pseudo element damage), battle.cpp:3920-3930
        if (c.Sd && c.Src.Unit?.Sc.Get(Status.Sc.SubWeaponProperty) is { } swp)
        {
            var bonusAtk = wd.WeaponAtk * swp.Val2 / 100;
            var bonusAtk2 = wd.WeaponAtk2 * swp.Val2 / 100;
            wd.WeaponAtk += AttrFix(c.Data, c.Rnd, bonusAtk, swp.Val1, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);
            wd.WeaponAtk2 += AttrFix(c.Data, c.Rnd, bonusAtk2, swp.Val1, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);
        }

        wd.WeaponAtk = AttrFix(c.Data, c.Rnd, wd.WeaponAtk, rightElement, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc, c.Target.Unit);
        wd.WeaponAtk2 = AttrFix(c.Data, c.Rnd, wd.WeaponAtk2, leftElement, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);

        wd.EquipAtk += EquipAttack(c);
        wd.EquipAtk = AttrFix(c.Data, c.Rnd, wd.EquipAtk, rightElement, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);
        wd.EquipAtk2 += EquipAttack(c);
        wd.EquipAtk2 = AttrFix(c.Data, c.Rnd, wd.EquipAtk2, leftElement, defEle, eleLv, 0, c.Src.Unit?.Sc, c.Target.Unit?.Sc);

        // AtkRate gives a static bonus from (W.ATK + E.ATK) (3940-3943)
        if (c.Sd && c.S.Bonus.AtkRate != 0)
        {
            wd.PercentAtk = (wd.WeaponAtk + wd.EquipAtk) * c.S.Bonus.AtkRate / 100;
            wd.PercentAtk2 = (wd.WeaponAtk2 + wd.EquipAtk2) * c.S.Bonus.AtkRate / 100;
        }
        AttackMasteries(c, wd);

        wd.Damage = 0;
        wd.Damage2 = 0;
    }

    /// <summary>battle_calc_attack_masteries: Renewal masteryAtk without skills is the forged-weapon star bonus.</summary>
    // Ported from rathena src/map/battle.cpp:3781-3878 and battle_addmastery 2277-2400 (commit 1c33058), GPL-3.0
    private static void AttackMasteries(Ctx c, Wd wd)
    {
        // battle_addmastery starts from 0 in Renewal and only adds skill levels
        wd.Damage = 0;
        wd.MasteryAtk = 0;
        if (IsLeftHanded(c))
        {
            wd.Damage2 = 0;
            wd.MasteryAtk2 = 0;
        }
        // battle_skill_stacks_masteries_vvs(skill_id, BCHK_ALL) (battle.cpp:3395-3418, 3794): some skills take no mastery
        if (c.Sd && !StacksMasteries(c.SkillId)) return;
        if (c.Sd)
        {
            wd.MasteryAtk = AddMastery(c, 0);
            if (IsLeftHanded(c)) wd.MasteryAtk2 = AddMastery(c, 1);
            // Additional ATK from Envenom is treated as mastery type damage
            if (c.SkillId == Skills.SkillIds.TF_POISON)
            {
                wd.MasteryAtk += 15 * c.SkillLv;
                if (IsLeftHanded(c)) wd.MasteryAtk2 += 15 * c.SkillLv;
            }
            // BS_HILTBINDING (battle.cpp:3814-3815)
            if (c.SkillId != 153 /* MC_CARTREVOLUTION */ && c.CheckSkill(Skills.SkillIds.BS_HILTBINDING) > 0)
            {
                wd.MasteryAtk += 4;
                if (IsLeftHanded(c)) wd.MasteryAtk2 += 4;
            }
        }
        // Star Crumb bonus damage
        wd.MasteryAtk += c.S.Rhw.Star;
        if (IsLeftHanded(c)) wd.MasteryAtk2 += c.S.Lhw.Star;
        // Spirit Sphere bonus damage (battle.cpp:3818-3819)
        var spheres = Skills.MonkSkills.SphereDamage(c.Src.Unit, c.SkillId, wd.Div);
        wd.MasteryAtk += spheres;
        if (IsLeftHanded(c)) wd.MasteryAtk2 += spheres;
        if (SkillMastery(c) is var own and not 0)
        {
            wd.MasteryAtk += own;
            if (IsLeftHanded(c)) wd.MasteryAtk2 += own;
        }
        // Status changes considered as masteries (battle.cpp:3852-3856, RENEWAL): SC_NIBELUNGEN's val2
        if (c.Src.Unit?.Sc is { } msc && Skills.BardSkills.MasteryAtk(msc) is var nbl and > 0)
        {
            wd.MasteryAtk += nbl;
            if (IsLeftHanded(c)) wd.MasteryAtk2 += nbl;
        }
        // SC_CAMOUFLAGE (battle.cpp:3858-3862): 30 ATK a second, as damage and as mastery
        if (Skills.RangerSkills.CamouflageSeconds(c.Src.Unit) is var camo and > 0)
        {
            wd.Damage += 30 * camo;
            wd.MasteryAtk += 30 * camo;
            if (IsLeftHanded(c)) { wd.Damage2 += 30 * camo; wd.MasteryAtk2 += 30 * camo; }
        }
        // SC_GN_CARTBOOST (battle.cpp:3864-3868): 10 ATK a level, as damage and as mastery
        if (Skills.GeneticSkills.CartBoostAtk(c.Src.Unit) is var cb and > 0)
        {
            wd.Damage += cb;
            wd.MasteryAtk += cb;
            if (IsLeftHanded(c)) { wd.Damage2 += cb; wd.MasteryAtk2 += cb; }
        }
    }

    private const int NvBreakthrough = 5075, GnTrainingSword = 2474; // skill.hpp

    /// <summary>The masteries of single skills: Throwing Mastery, Tooth of Warg, the ATK of a cannonball.</summary>
    // Ported from rathena src/map/battle.cpp:3821-3850 (commit 1c33058), GPL-3.0
    private static long SkillMastery(Ctx c) => !c.Sd ? 0 : c.SkillId switch
    {
        Skills.NinjaSkills.NJ_SYURIKEN => 3 * c.CheckSkill(Skills.NinjaSkills.NJ_TOBIDOUGU),
        Skills.RangerSkills.RA_WUGDASH or Skills.RangerSkills.RA_WUGSTRIKE or Skills.RangerSkills.RA_WUGBITE => 30 * c.CheckSkill(Skills.RangerSkills.RA_TOOTHOFWUG),
        // the cannonball is not influenced by P.ATK, so it is a mastery attack
        2477 /* GN_CARTCANNON */ or Skills.MechanicSkills.NC_ARMSCANNON => AttrFix(c.Data, c.Rnd, c.S.ArrowAtk, c.S.Bonus.ArrowEle, c.Target.DefElement, c.Target.ElementLevel,
            0, c.Src.Unit?.Sc, c.Target.Unit?.Sc),
        _ => 0,
    };

    /// <summary>battle_skill_stacks_masteries_vvs for BCHK_ALL (battle.cpp:3395-3418, RENEWAL).</summary>
    private static bool StacksMasteries(int skillId) => skillId is not (480 /* PA_SHIELDCHAIN */ or Skills.SkillIds.CR_SHIELDBOOMERANG
        or Skills.SkillIds.AM_ACIDTERROR or Skills.SkillIds.MO_INVESTIGATE or Skills.SkillIds.MO_EXTREMITYFIST or 368 /* PA_SACRIFICE */
        or 2008 /* RK_DRAGONBREATH */ or 5004 /* RK_DRAGONBREATH_WATER */ or 2267 /* NC_SELFDESTRUCTION */ or 2310 /* LG_SHIELDPRESS */
        or 2323 /* LG_EARTHDRIVE */ or 731 /* NPC_DRAGONBREATH */);

    /// <summary>battle_addmastery (Renewal: starts from 0).</summary>
    // Ported from rathena src/map/battle.cpp:2277-2400 (commit 1c33058), GPL-3.0
    private static long AddMastery(Ctx c, int type)
    {
        long damage = 0;
        int skill;
        if ((skill = c.CheckSkill(Skills.SkillIds.AL_DEMONBANE)) > 0 && c.Target.Type == BlType.Mob
            && (StatusChange.IsUndead(c.Target.Race, c.Target.DefElement, c.Conf) || c.Target.Race == 6)) // RC_DEMON
            damage += (long)(skill * ((c.Pc?.Character.BaseLevel ?? 0) / 20.0 + 3.0));
        // RA_RANGERMAIN: RC_BRUTE 2, RC_PLANT 3, RC_FISH 5, RC_PLAYER_DORAM 11 (battle.cpp:2295-2296)
        if (c.Target.Race is 2 or 3 or 5 or 11) damage += c.CheckSkill(Skills.RangerSkills.RA_RANGERMAIN) * 5;
        // HT_BEASTBANE: RC_INSECT 4, RC_BRUTE 2, RC_PLAYER_DORAM 11; the Hunter link adds the base STR (battle.cpp:2302-2306)
        if ((skill = c.CheckSkill(Skills.SkillIds.HT_BEASTBANE)) > 0 && c.Target.Race is 4 or 2 or 11)
        {
            damage += skill * 4;
            if (c.Pc is { } hsd && Skills.SoulLinkerSkills.HasSpirit(hsd, Skills.SoulLinkerSkills.SL_HUNTER)) damage += hsd.Character.Str;
        }
        // RENEWAL: Weapon Research bonus applies to all weapons
        if ((skill = c.CheckSkill(Skills.SkillIds.BS_WEAPONRESEARCH)) > 0) damage += skill * 2;
        if ((skill = c.CheckSkill(NvBreakthrough)) > 0) damage += 15 * skill + (skill > 4 ? 25 : 0); // BREAKTHROUGH
        if (c.Pc is { } csd) damage += damage * Skills.SpiritCharms.MasteryRate(csd, c.Target.DefElement) / 100; // battle.cpp:2317-2324
        var weapon = type == 0 ? c.S.WeaponType1 : c.S.WeaponType2;
        damage += Skills.ThirdJobHooks2.Mastery(c.CheckSkill, c.Target.DefElement, weapon); // NC_RESEARCHFE, NC_MADOLICENCE, NC_TRAININGAXE (battle.cpp:2297-2300, 2363-2371)
        switch (weapon)
        {
            case 2: // W_1HSWORD
                if ((skill = c.CheckSkill(Skills.SkillIds.AM_AXEMASTERY)) > 0) damage += skill * 3; // RENEWAL
                goto case 1;
            case 1: // W_DAGGER
                if ((skill = c.CheckSkill(Skills.SkillIds.SM_SWORD)) > 0) damage += skill * 4;
                if ((skill = c.CheckSkill(GnTrainingSword)) > 0) damage += skill * 10;
                break;
            case 3: // W_2HSWORD
                if ((skill = c.CheckSkill(Skills.SkillIds.SM_TWOHAND)) > 0) damage += skill * 4;
                break;
            case 4: // W_1HSPEAR
            case 5: // W_2HSPEAR
                // battle.cpp:2348-2356: 5 per level on a Peco or a dragon, 10 more with RK_DRAGONTRAINING
                if ((skill = c.CheckSkill(Skills.SkillIds.KN_SPEARMASTERY)) > 0)
                {
                    damage += skill * ((c.Pc?.Character.Option & (UnitOption.OptionRiding | UnitOption.OptionDragon)) != 0 ? 5 : 4);
                    if (c.CheckSkill(Skills.RuneKnightSkills.RK_DRAGONTRAINING) > 0) damage += skill * 10; // battle.cpp:2354-2355
                }
                break;
            case 6: // W_1HAXE
            case 7: // W_2HAXE
                if ((skill = c.CheckSkill(Skills.SkillIds.AM_AXEMASTERY)) > 0) damage += skill * 3;
                break;
            case 8: // W_MACE
            case 9: // W_2HMACE
                if ((skill = c.CheckSkill(Skills.SkillIds.PR_MACEMASTERY)) > 0) damage += skill * 3;
                break;
            case 0: // W_FIST: 10 ATK a level of Running with bare hands (battle.cpp:2373-2375)
                if ((skill = c.CheckSkill(Skills.TaekwonSkills.TK_RUN)) > 0) damage += skill * 10;
                goto case 12;
            case 12: // W_KNUCKLE
                if ((skill = c.CheckSkill(Skills.SkillIds.MO_IRONHAND)) > 0) damage += skill * 3;
                break;
            case 13: // W_MUSICAL
                if ((skill = c.CheckSkill(Skills.SkillIds.BA_MUSICALLESSON)) > 0) damage += skill * 3;
                break;
            case 14: // W_WHIP
                if ((skill = c.CheckSkill(Skills.SkillIds.DC_DANCINGLESSON)) > 0) damage += skill * 3;
                break;
            case 15: // W_BOOK
                if ((skill = c.CheckSkill(Skills.SkillIds.SA_ADVANCEDBOOK)) > 0) damage += skill * 3;
                break;
            case 16: // W_KATAR
                if ((skill = c.CheckSkill(Skills.SkillIds.AS_KATAR)) > 0) damage += skill * 3;
                break;
        }
        return damage;
    }

    /// <summary>Renewal weapon ATK for players: variance, STR/DEX bonus, overrefine, size fix.</summary>
    // Ported from rathena src/map/battle.cpp:2443-2495 (commit 1c33058), GPL-3.0
    private static int BaseWeaponAttack(Ctx c, WeaponStatus wa, bool left, bool critical)
    {
        var s = c.S;
        var atkmin = (ushort)(left ? s.Watk2 : s.Watk);
        var atkmax = atkmin;
        long damage = atkmin;

        if (c.Sd && wa.Equipped)
        {
            short baseStat = s.Weapon switch
            {
                WBow or WMusical or WWhip or >= WRevolver and <= WGrenade
                    => Skills.SummonerSkills.StrForRanged(c.Pc) ? (short)s.Str : (short)s.Dex, // SU_SOULATTACK (battle.cpp:2465-2468)
                _ => (short)s.Str,
            };
            var variance = 5.0f * wa.Atk * wa.WeaponLevel / 100.0f;
            var baseStatBonus = wa.Atk * baseStat / 200.0f;

            atkmin = (ushort)Math.Max(0, (int)(atkmin - variance + baseStatBonus));
            atkmax = (ushort)Math.Min(ushort.MaxValue, (int)(atkmax + variance + baseStatBonus));

            damage = critical || (c.Src.Unit?.Sc.Has(Status.Sc.MaximizePower) ?? false) ? atkmax : RndValue(c.Rnd, atkmin, atkmax);
        }

        AddWeaponDamage(c, ref damage, wa);
        damage = SizeFix(c, damage, wa, c.Src.Unit?.Sc.Has(Status.Sc.WeaponPerfection) ?? false);
        return (int)CapValue(damage, int.MinValue, int.MaxValue);
    }

    /// <summary>common/random.hpp rnd_value(min, max): uniform in [min, max]. Drawn here as min + rnd() % (max - min + 1).</summary>
    private static int RndValue(IBattleRandom rnd, int min, int max)
    {
        if (min > max) (min, max) = (max, min);
        return min + rnd.Next(max - min + 1);
    }

    /// <summary>battle_add_weapon_damage: overrefine, then the hand's bWeaponDamageRate.</summary>
    // Ported from rathena src/map/battle.cpp:2407-2424 (commit 1c33058), GPL-3.0
    private static void AddWeaponDamage(Ctx c, ref long damage, WeaponStatus wa)
    {
        if (!c.Sd) return;
        if (wa.Overrefine != 0) damage = damage + c.Rnd.Next(wa.Overrefine) + 1;
        var wtype = ReferenceEquals(wa, c.S.Lhw) ? c.S.WeaponType2 : c.S.WeaponType1;
        var rates = c.S.Bonus.WeaponDamageRate;
        if (wtype >= 0 && wtype < rates.Length && rates[wtype] != 0) damage += damage * rates[wtype] / 100;
    }

    // Ported from rathena src/map/battle.cpp:2427-2433 (commit 1c33058), GPL-3.0
    private static long SizeFix(Ctx c, long damage, WeaponStatus wa, bool weaponPerfection)
    {
        if (c.Sd && !c.S.Bonus.NoSizeFix && !weaponPerfection) // special_state.no_sizefix (bNoSizeFix)
            damage = damage * AtkMod(wa, c.Target.Size) / 100;
        return CapValue(damage, int.MinValue, int.MaxValue);
    }

    private static int AtkMod(WeaponStatus wa, int size) => size >= 0 && size < wa.AtkMods.Length ? wa.AtkMods[size] : 100;

    /// <summary>battle_calc_equip_attack: equipment ATK plus the ammo's ATK for arrow attacks.</summary>
    // Ported from rathena src/map/battle.cpp:3431-3449 (commit 1c33058), GPL-3.0
    private static int EquipAttack(Ctx c)
    {
        var eatk = 0;
        if (c.Sd && IsSkillUsingArrow(c) && !c.S.AmmoIsCannonball)
            eatk += c.S.ArrowAtk;
        return eatk + c.S.Eatk;
    }

    /// <summary>battle_calc_base_damage(src, status, &amp;rhw, sc, size, 0) for a non-player (NPC_EARTHQUAKE, battle.cpp:5951).</summary>
    internal static long MobBaseDamage(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd) =>
        BaseDamage(new Ctx(src, target, data, rnd), src.Status.Rhw, false);

    /// <summary>
    /// battle_calc_base_damage(src, status, &amp;rhw, sc, size, 0) for any unit (SC_CRESCENTELBOW's reflected base,
    /// battle.cpp:5211). A player's minimum is DEX scaled by the weapon level and its size fix uses sizeOf's size.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:2515-2635 (commit 1c33058), GPL-3.0
    public static long RightHandBaseDamage(BattleUnit src, BattleUnit sizeOf, GameData data, IBattleRandom rnd)
    {
        var c = new Ctx(src, sizeOf, data, rnd);
        if (!c.Sd) return BaseDamage(c, c.S.Rhw, false);
        var wa = c.S.Rhw;
        uint atkmax = (uint)Math.Max(0, wa.Atk), atkmin = (uint)Math.Max(0, c.S.Dex); // normal attacks: atkmin = dex
        if (wa.WeaponLevel > 0) atkmin = atkmin * (uint)(80 + wa.WeaponLevel * 20) / 100; // IT_WEAPON in the right hand
        if (atkmin > atkmax) atkmin = atkmax;
        if (src.Unit?.Sc.Has(Status.Sc.MaximizePower) ?? false) atkmin = atkmax; // battle.cpp:2566-2567
        long damage = (atkmax > atkmin ? c.Rnd.Next((int)(atkmax - atkmin)) : 0) + atkmin;
        if (!c.S.Bonus.NoSizeFix) damage = damage * AtkMod(wa, sizeOf.Size) / 100; // size fix only for players
        damage += c.S.Batk; // finally, add baseatk
        AddWeaponDamage(c, ref damage, wa);
        return damage;
    }

    /// <summary>battle_calc_base_damage for monsters and other non-players (BDMG_CRIT only).</summary>
    // Ported from rathena src/map/battle.cpp:2515-2635 (commit 1c33058), GPL-3.0
    private static long BaseDamage(Ctx c, WeaponStatus wa, bool crit)
    {
        uint atkmin = (uint)wa.Atk, atkmax = (uint)wa.Atk2;
        if (atkmin > atkmax) atkmin = atkmax;
        if (c.Src.Unit?.Sc.Has(Status.Sc.MaximizePower) ?? false) atkmin = atkmax; // battle.cpp:2566-2567
        long damage = !crit
            ? (atkmax > atkmin ? c.Rnd.Next((int)(atkmax - atkmin)) : 0) + atkmin
            : atkmax;
        if (c.Src.Unit is Units.Elemental ele && Units.ElementalPort.OnItsInsignia(ele)) damage += damage * 20 / 100; // battle.cpp:2582-2619
        damage += c.S.Batk; // add baseatk
        if (crit) damage = damage * 14 / 10; // RENEWAL
        return damage;
    }

    /// <summary>battle_calc_attack_skill_ratio: battle_get_atkpercent (100 with no status changes) + bonus.skill_ratio (0).</summary>
    // Ported from rathena src/map/battle.cpp:4407-4473 and 4355-4397 (commit 1c33058), GPL-3.0
    private static int SkillRatio(Ctx c, Wd wd)
    {
        // RENEWAL: the ATK percent modifier first (battle_get_atkpercent; 100 for players unless the skill stacks masteries)
        // (battle_skill_stacks_masteries_vvs is false only for second-job and later skills such as PA_SHIELDCHAIN)
        // battle.cpp:4418-4421: not for PA_SACRIFICE; battle_get_atkpercent returns 100 for a player whose skill does not stack
        // masteries (battle.cpp:4357-4358: PA_SHIELDCHAIN, CR_SHIELDBOOMERANG, AM_ACIDTERROR, ...), monsters keep it
        var skillratio = c.Src.Unit is { } su && c.SkillId != 368 /* PA_SACRIFICE */ && (!c.Sd || StacksMasteries(c.SkillId))
            ? StatusChangeCalc.AtkPercent(su.Sc) : 100;
        if (c.Src.Unit is { } u && c.SkillId != 368 /* PA_SACRIFICE */)
        {
            if (c.Sd) skillratio += c.S.Bonus.SkillRatio; // bSkillRatio (battle.cpp:4423-4424)
            if (u.Sc.Get(Status.Sc.OverThrust) is { } ot) skillratio += ot.Val3; // battle.cpp:4425-4426
            if (u.Sc.Get(Status.Sc.MaxOverThrust) is { } mot) skillratio += mot.Val2;
            // battle.cpp:4435-4445: Poison React's boosted attack (Combat.BattleWeaponAttack poisons and ends it)
            if ((c.SkillId == 0 || c.SkillId == Skills.SkillIds.KN_AUTOCOUNTER) && u.Sc.Get(Status.Sc.PoisonReact) is { Val4: 1 } pr)
                skillratio += 30 * (c.Pc is not null ? c.CheckSkill(Skills.SkillIds.AS_POISONREACT) : pr.Val1);
            skillratio += Skills.ThirdJobExtras.RatioBonus(c.Src, c.Target); // SC_CRUSHSTRIKE, SC_GIANTGROWTH (battle.cpp:4446-4463)
            skillratio += Skills.LordKnightSkills.RatioBonus(u.Sc); // SC_BERSERK (battle.cpp:4429-4434)
        }
        if (c.Impl is { } impl) impl.CalculateSkillRatio(c.Src, c.Target, c.SkillLv, ref skillratio, c.MiscFlag);
        _ = wd;
        return skillratio;
    }

    /// <summary>battle_calc_skill_constant_addition for the skills ported so far.</summary>
    // Ported from rathena src/map/battle.cpp:4485-4520 (commit 1c33058), GPL-3.0
    private static long ConstantAddition(Ctx c) => c.SkillId switch
    {
        Skills.SkillIds.MO_EXTREMITYFIST => 250 + 150 * c.SkillLv,
        121 /* HT_FREEZINGTRAP */ when c.Sd => 40 * c.CheckSkill(Skills.RangerSkills.RA_RESEARCHTRAP), // RENEWAL, battle.cpp:4517-4522
        Skills.PaladinSkills.PA_SHIELDCHAIN => Skills.PaladinSkills.ShieldChainAdd(c.Pc, c.SkillLv, c.Rnd), // battle.cpp:4496-4508
        _ => 0,
    };

    /// <summary>Res reduction, before DEF.</summary>
    // Ported from rathena src/map/battle.cpp:5580-5611 (commit 1c33058), GPL-3.0
    private static void ResReduction(Ctx c, Wd wd)
    {
        if (wd.Damage + wd.Damage2 == 0 || c.T.Res <= 0) return;
        var res = (short)c.T.Res;
        var ignoreRes = (short)Skills.CardinalSkills.IgnoreRes(c.Src, c.Target.Race); // ignore_res_by_race bonuses, SC_A_TELUM, SC_POTENT_VENOM
        ignoreRes = (short)Math.Min(ignoreRes, c.Cfg("max_res_mres_ignored", 50));
        res = (short)(res - ignoreRes * res / 100.0);
        var factor = (double)(float)(res / (res + 400.0)) * 80.0 / 100.0;
        wd.Damage -= (long)(factor * wd.Damage);
        wd.Damage2 -= (long)(factor * wd.Damage2);
    }

    /// <summary>CR_GRANDCROSS / NPC_GRANDDARKNESS: the ATK part (initialize_weapon_data + battle_calc_skill_base_damage).</summary>
    // Ported from rathena src/map/battle.cpp:6176-6184 (RENEWAL) (commit 1c33058), GPL-3.0
    internal static long GrandCrossAtk(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, int mflag)
    {
        var c = new Ctx(src, target, data, rnd, skillId, lv, mflag);
        var wd = InitializeWeaponData(c);
        SkillBaseDamage(c, wd);
        return c.Sd ? wd.StatusAtk + wd.WeaponAtk + wd.EquipAtk + wd.PercentAtk : wd.Damage;
    }

    /// <summary>battle_calc_defense_reduction on a magic damage value (Grand Cross, NK_SIMPLEDEFENSE).</summary>
    // Ported from rathena src/map/battle.cpp:6199-6201 (commit 1c33058), GPL-3.0
    internal static long SimpleDefense(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, int mflag, long damage)
    {
        var c = new Ctx(src, target, data, rnd, skillId, lv, mflag);
        var wd = new Wd { Damage = damage, Flag = BfMagic | BfSkill };
        DefenseReduction(c, wd);
        return wd.Damage;
    }

    /// <summary>Renewal DEF: damage * (4000 + DEF) / (4000 + 10 * DEF) - soft DEF.</summary>
    // Ported from rathena src/map/battle.cpp:4720-4884 (commit 1c33058), GPL-3.0
    private static void DefenseReduction(Ctx c, Wd wd)
    {
        // status_get_def (status.cpp:9086): defType is int16 in Renewal; cast-time reduction not ported
        var def1 = (short)CapValue(c.T.Def, short.MinValue, short.MaxValue);
        var def2 = (short)c.T.Def2;
        if (c.Sd)
        {
            // ignore_def_by_race / ignore_def_by_class (4734-4741)
            var b = c.S.Bonus;
            int tclass = AegisClass(c.Target);
            var i = b.IgnoreDefByRace[Idx(c.Target.Race, BonusDims.RcMax)] + b.IgnoreDefByRace[BonusDims.RcAll];
            i += b.IgnoreDefByClass[Idx(tclass, BonusDims.ClassMax)] + b.IgnoreDefByClass[BonusDims.ClassAll];
            if (i != 0)
            {
                i = Math.Min(i, 100); // cap it to 100 for 0 def min
                def1 = (short)(def1 - def1 * i / 100);
                def2 = (short)(def2 - def2 * i / 100);
            }
            // Kagerou / Oboro earth charms of the attacker: +10 % equip DEF each (4743-4747)
            if (EarthCharms(c) is var ec and > 0) def1 = (short)(def1 * (100 + 10 * ec) / 100);
        }
        // SC_EXPIATIO on the attacker: 5 % less DEF a level (battle.cpp:4750-4756)
        if (Skills.ArchBishopSkills.ExpiatioIgnore(c.Src.Unit) is var ei and > 0)
        {
            ei = Math.Min(ei, 100); // cap it to 100 for 0 def min
            def1 = (short)(def1 * (100 - ei) / 100);
            def2 = (short)(def2 * (100 - ei) / 100);
        }
        // SC_FORCEOFVANGUARD on the target: more DEF (battle.cpp:4759-4763)
        if (Skills.ThirdJobHooks2.TargetDefRate(c.Target.Unit) is var fov and > 0) def1 = (short)(def1 * (100 + fov) / 100);
        // SC_CAMOUFLAGE on the target: 5 % less DEF a second (battle.cpp:4765-4771)
        if (c.Target.Unit?.Sc.Get(Skills.RangerSc.Camouflage) is { } tcamo)
        {
            var ci = Math.Min(5 * tcamo.Val3, 100);
            def1 = (short)(def1 * (100 - ci) / 100);
            def2 = (short)(def2 * (100 - ci) / 100);
        }
        def1 = (short)(def1 + Skills.ThirdJobExtras.TargetDef1(c.Target.Unit)); // SC_GT_REVITALIZE (battle.cpp:4773-4774)
        // SC_OVERED_BOOST on a player target: DEF to val4 % (50 %) (battle.cpp:4776-4777)
        if (c.Target.Type == BlType.Pc && c.Target.Unit?.Sc.Get(Skills.HomunSSkills.ScOveredBoost) is { } tob)
            def1 = (short)(def1 * tob.Val4 / 100);

        var vitType = c.Cfg("vit_penalty_type", 1);
        if (vitType != 0 && (c.Cfg("vit_penalty_target", (int)BlType.Pc) & (int)c.Target.Type) != 0)
        {
            var count = c.Cfg("vit_penalty_count", 3);
            var num = c.Cfg("vit_penalty_num", 5);
            // Official servers limit the count to 22 targets
            var targetCount = (byte)Math.Min(c.Target.TargetedCount, 100 / num + (count - 1));
            if (targetCount >= count)
            {
                if (vitType == 1)
                {
                    def1 = (short)(def1 * (100 - (targetCount - (count - 1)) * num) / 100);
                    def2 = (short)(def2 * (100 - (targetCount - (count - 1)) * num) / 100);
                }
                else
                {
                    def1 = (short)(def1 - (targetCount - (count - 1)) * num);
                    def2 = (short)(def2 - (targetCount - (count - 1)) * num);
                }
            }
            if (def2 < 1) def2 = 1;
        }
        if (c.SkillId == Skills.SkillIds.AM_ACIDTERROR) def2 = 0; // RENEWAL: ignore only status defense (battle.cpp:4800-4803)

        // Renewal soft DEF is def2 for players and monsters alike; a player has more of it against some monsters (4807-4828)
        var vitDef = def2;
        if (c.Target.Unit is Units.Player tsd && c.Src.Type == BlType.Mob)
        {
            // Divine Protection: undead element or race, demons
            if (StatusChange.IsUndead(c.Src.Race, c.Src.DefElement, c.Conf) || c.Src.Race == 6 /* RC_DEMON */)
                if (Skills.SkillTree.Check(tsd, Skills.SkillIds.AL_DP) is var dp and > 0)
                    vitDef = (short)(vitDef + (int)((float)(tsd.Character.BaseLevel / 25.0 + 3.0) * dp + 0.5));
            // Main Ranger: brutes, plants, fish, Dorams
            if (c.Src.Race is 2 or 3 or 5 or 11) vitDef = (short)(vitDef + Skills.SkillTree.Check(tsd, Skills.RangerSkills.RA_RANGERMAIN) * 5);
            // Research of Fire and Earth
            if (c.Src.DefElement is 3 or 2) vitDef = (short)(vitDef + Skills.SkillTree.Check(tsd, Skills.MechanicSkills.NC_RESEARCHFE) * 10);
        }

        var wdt = c.Cfg("weapon_defense_type", 0);
        if (wdt != 0)
        {
            vitDef = (short)(vitDef + def1 * wdt);
            def1 = 0;
        }

        // NK_SIMPLEDEFENSE (battle.cpp:4847-4853): a flat reduction that bypasses the RE DEF formula (Grand Cross)
        if (c.Skill?.Nk.Contains("SimpleDefense") == true)
        {
            wd.Damage -= def1 + vitDef;
            if (IsLeftHanded(c)) wd.Damage2 -= def1 + vitDef;
            return;
        }
        if (def1 == -400) def1 = -399; // -400 divides by 0
        // is_attack_piercing (battle.cpp:3165-3200): Occult Impaction, or the hand's bDefRatioAtk* bonuses.
        // Pierce defence gains 1 atk per def/2 (battle.cpp:4862-4865)
        var pierce = IsPiercing(c, left: false);
        var pierceL = IsPiercing(c, left: true);
        if (pierce || pierceL)
        {
            var add = (long)def1 * SkillRatio(c, wd) / 200;
            if (pierce) wd.Damage += add;
            if (pierceL && IsLeftHanded(c)) wd.Damage2 += add;
        }
        if (!IgnoresDef(c, left: false) && !pierce)
            wd.Damage = wd.Damage * (4000 + def1) / (4000 + 10 * def1) - vitDef;
        if (IsLeftHanded(c) && !IgnoresDef(c, left: true) && !pierceL)
            wd.Damage2 = wd.Damage2 * (4000 + def1) / (4000 + 10 * def1) - vitDef;
    }

    // Ported from rathena src/map/battle.cpp:4894-4941 (commit 1c33058), GPL-3.0
    private static void PostDefense(Ctx c, Wd wd)
    {
        if (Skills.LordKnightSkills.AuraBlade(c.Src) is var aura and > 0) // SC_AURABLADE (battle.cpp:4917-4925, RENEWAL)
        {
            wd.Damage += aura;
            if (IsLeftHanded(c)) wd.Damage2 += aura;
        }
        MinDamage(c, wd, 1);
        // RENEWAL: Sonic Acceleration (battle.cpp:4933-4939)
        if (c.SkillId == Skills.SkillIds.AS_SONICBLOW && c.CheckSkill(Skills.SkillIds.AS_SONICACCEL) > 0)
            AtkAddRate(c, wd, 90);
    }

    /// <summary>battle_min_damage: right hand to min, left hand to 0.</summary>
    // Ported from rathena src/map/battle.cpp:3578-3589 (commit 1c33058), GPL-3.0
    private static void MinDamage(Ctx c, Wd wd, long min)
    {
        if (IsRightHanded(c)) wd.Damage = Math.Max(wd.Damage, min);
        if (IsLeftHanded(c)) wd.Damage2 = Math.Max(wd.Damage2, 0);
    }

    // Ported from rathena src/map/battle.cpp:3645-3771 (commit 1c33058), GPL-3.0
    private static void ElementDamage(Ctx c, Wd wd, int rightElement, int leftElement)
    {
        if (wd.Damage > 0 || wd.Damage2 > 0)
        {
            // Non-player basic attacks are non-elemental, they deal 100% against all defense elements
            if ((c.Cfg("attack_attr_none", ~(int)BlType.Pc) & (int)c.Src.Type) != 0)
                return;
            // Renewal players were attr-fixed per part in battle_calc_damage_parts
            if (!c.Sd || c.SkillId == Skills.PaladinSkills.PA_SACRIFICE) // Martyr's Reckoning has no ATK parts (battle.cpp:3659-3667)
            {
                wd.Damage = AttrFix(c.Data, c.Rnd, wd.Damage, rightElement, c.Target.DefElement, c.Target.ElementLevel, 1);
                if (IsLeftHanded(c))
                    wd.Damage2 = AttrFix(c.Data, c.Rnd, wd.Damage2, leftElement, c.Target.DefElement, c.Target.ElementLevel, 1);
            }
        }
        // Forced to neutral skills (battle.cpp:3685-3701): they gain the weapon element but the final damage is neutral
        if ((wd.Damage > 0 || wd.Damage2 > 0) && c.Skill is { } fsk && !fsk.Nk.Contains("IgnoreElement")
            && (c.SkillId is Skills.SkillIds.MO_INVESTIGATE or Skills.SkillIds.MO_EXTREMITYFIST or Skills.SkillIds.CR_SHIELDBOOMERANG
                or 480 /* PA_SHIELDCHAIN */ or 153 /* MC_CARTREVOLUTION */ or 365 /* HW_MAGICCRASHER */
                || Skills.ThirdJobExtras.ForcedNeutral(c.SkillId))) // SR_FALLENEMPIRE, SR_CRESCENTELBOW_AUTOSPELL, SR_GATEOFHELL (3694-3696)
        {
            wd.Damage = AttrFix(c.Data, c.Rnd, wd.Damage, EleNeutral, c.Target.DefElement, c.Target.ElementLevel, 1);
            if (IsLeftHanded(c)) wd.Damage2 = AttrFix(c.Data, c.Rnd, wd.Damage2, EleNeutral, c.Target.DefElement, c.Target.ElementLevel, 1);
        }
        // Cap damage to 0
        if (c.Cfg("attribute_recover", 1) == 0) MinDamage(c, wd, 0);
    }

    /// <summary>battle_attr_fix without status changes. flag &amp; 1 allows negative results even with attribute_recover off.</summary>
    // Ported from rathena src/map/battle.cpp:511-717 (commit 1c33058), GPL-3.0
    public static long AttrFix(GameData data, IBattleRandom rnd, long damage, int atkElem, int defType, int defLv, int flag = 0,
        Status.StatusChanges? srcSc = null, Status.StatusChanges? tsc = null, Units.Unit? target = null)
    {
        if (!Skills.GeneticSkills.WallFireHit(target, atkElem)) return 0; // fire on Wall of Thorn (battle.cpp:568-587)
        if (atkElem < 0 || atkElem >= AttrFixDb.EleMax) // !CHK_ELEMENT
            atkElem = rnd.Next(AttrFixDb.EleAll);
        if (defType < 0 || defType >= AttrFixDb.EleMax || defLv < 1 || defLv > AttrFixDb.MaxEleLevel)
            return damage; // ShowError in rathena
        var ratio = data.AttrFix.Get(defLv, atkElem, defType);
        ratio += Skills.SageSkills.FieldElementBonus(srcSc, atkElem); // SC_VOLCANO / VIOLENTGALE / DELUGE (battle.cpp:527-552)
        ratio = Skills.WarlockSkills.TelekinesisAttr(srcSc, atkElem, ref damage, ratio); // SC_TELEKINESIS_INTENSE (battle.cpp:554-563)
        ratio += Skills.ArchBishopSkills.OratioRatio(tsc, atkElem); // SC_ORATIO on the target (battle.cpp:628-633)
        ratio += Skills.ThirdJobHooks2.AttrRatio(tsc, atkElem, false); // SC_*_INSIGNIA on the target (battle.cpp:605-675)
        ratio += Skills.GuillotineCrossSkills.AttrRatio(tsc, atkElem); // SC_VENOMIMPRESS on the target (battle.cpp:635-641)
        ratio += Skills.ProfessorSkills.SpiderWebFire(tsc, target, atkElem); // SC_SPIDERWEB (battle.cpp:590-600)
        ratio += Skills.NpcStatusSkills.AttrRatio(tsc, target, atkElem); // SC_WIDEWEB, SC_BURNT, SC_SOULCURSE (battle.cpp:612-625, 687-700)
        ratio += Skills.NinjaGunHooks.AttrRatio(tsc, atkElem); // SC_ANTI_M_BLAST on the target (battle.cpp:678-684)
        if (data.Battle.Get("attribute_recover", 1) == 0 && (flag & 1) == 0 && ratio < 0)
            ratio = 0;
        // In renewal, reductions are always rounded down so damage can never reach 0 unless ratio is 0
        return damage - damage * (100 - ratio) / 100;
    }

    // Ported from rathena src/map/battle.cpp:4247-4257 (commit 1c33058), GPL-3.0
    private static void ApplyDivFix(Ctx c, Wd wd)
    {
        if (wd.Damage != 0)
        {
            // DAMAGE_DIV_FIX
            if (wd.Div < 0) { wd.Div *= -1; wd.Damage /= wd.Div; }
            wd.Damage *= wd.Div;
            if (wd.Damage < wd.Div && (c.Cfg("skill_min_damage", 2 | 4) & wd.Flag) != 0)
                wd.Damage = wd.Div;
        }
        else if (wd.Div < 0)
            wd.Div *= -1;
    }

    /// <summary>Plants: 1 damage per hit; the Emperium also takes the GvG rules (Battle/WoeBattle.cs).</summary>
    // Ported from rathena src/map/battle.cpp:4951-5017 (commit 1c33058), GPL-3.0
    private static void AttackPlant(Ctx c, Wd wd)
    {
        var attackHits = wd.DmgLv != DamageLevel.Flee;
        if (attackHits || wd.Damage > 0) wd.Damage = 1;
        if (IsLeftHanded(c) && (attackHits || wd.Damage2 > 0))
            wd.Damage2 = c.Sd && c.S.Weapon == WKatar ? 0 : 1;
        if (attackHits && c.Target.Unit is { } tu && WoeBattle.IsEmperiumTarget(tu) && c.Src.Unit is { } su)
        {
            // battle.cpp:4981-4997
            if (!WoeBattle.CanHitGvgTarget(su, tu, c.SkillId, c.SkillId != 0 ? BfSkill : 0, c.Data)
                && tu.Map?.World is { } w && WoeBattle.FlagGvg2(w, tu.Map.Name))
            {
                wd.Damage = wd.Damage2 = 0;
                return;
            }
            if (wd.Damage > 0)
            {
                wd.Damage = AttrFix(c.Data, c.Rnd, wd.Damage, WeaponElement(c, left: false), c.Target.DefElement, c.Target.ElementLevel);
                wd.Damage = WoeBattle.CalcGvgDamage(su, tu, wd.Damage, c.SkillId, wd.Flag, c.Data);
            }
            else if (wd.Damage2 > 0)
            {
                wd.Damage2 = AttrFix(c.Data, c.Rnd, wd.Damage2, WeaponElement(c, left: true), c.Target.DefElement, c.Target.ElementLevel);
                wd.Damage2 = WoeBattle.CalcGvgDamage(su, tu, wd.Damage2, c.SkillId, wd.Flag, c.Data);
            }
            return;
        }
        // Raging Trifecta Blow and Occult Impaction's spheres do not split the damage on a plant (battle.cpp:5000-5007)
        if (c.SkillId is 263 /* MO_TRIPLEATTACK */ or Skills.SkillIds.MO_FINGEROFFENSIVE && wd.Div < 0) wd.Div *= -1;
        ApplyDivFix(c, wd);
        if (wd.Damage > 1 && wd.Damage2 > 0)
        {
            wd.Damage = 1;
            wd.Damage2 = 1;
        }
    }

    // Ported from rathena src/map/battle.cpp:5027-5076 (commit 1c33058), GPL-3.0
    private static void LeftRightHands(Ctx c, Wd wd)
    {
        if (c.Sd)
        {
            var mapId = c.Src.Player is { } p ? c.Data.Jobs.Get(p.Character.Class)?.MapId ?? 0 : 0;
            if (c.S.Weapon == WKatar)
            {
                var tfDouble = c.CheckSkill(Skills.SkillIds.TF_DOUBLE);
                wd.Damage2 = wd.Damage * (1 + tfDouble * 2) / 100;
            }
            else if (IsLeftHanded(c))
            {
                // only a left-hand weapon: the main hand is an unarmed attack
                if (IsRightHanded(c) && wd.Damage != 0)
                {
                    int asRight = c.CheckSkill(Skills.SkillIds.AS_RIGHT), koRight = c.CheckSkill(3002 /* KO_RIGHT */);
                    if ((mapId & JobDb.FirstMask) == MapIdThief) wd.Damage = wd.Damage * (50 + asRight * 10) / 100;
                    else if (mapId == MapIdKagerouOboro) wd.Damage = wd.Damage * (70 + koRight * 10) / 100;
                    if (wd.Damage < 1) wd.Damage = 1;
                }
                // left hand damage is always adjusted
                if (wd.Damage2 != 0)
                {
                    int asLeft = c.CheckSkill(Skills.SkillIds.AS_LEFT), koLeft = c.CheckSkill(3003 /* KO_LEFT */);
                    if ((mapId & JobDb.FirstMask) == MapIdThief) wd.Damage2 = wd.Damage2 * (30 + asLeft * 10) / 100;
                    else if (mapId == MapIdKagerouOboro) wd.Damage2 = wd.Damage2 * (50 + koLeft * 10) / 100;
                    if (wd.Damage2 < 1) wd.Damage2 = 1;
                }
            }
        }

        if (!IsRightHanded(c) && !IsLeftHanded(c) && wd.Damage != 0) wd.Damage = 0;
        if (!IsLeftHanded(c) && wd.Damage2 != 0) wd.Damage2 = 0;
    }

    /// <summary>battle_calc_attack_gvg_bg on a normal map: battle_calc_damage per hand (no GvG/BG rates, no reflect).</summary>
    // Ported from rathena src/map/battle.cpp:5102-5156 (commit 1c33058), GPL-3.0
    private static void GvgBg(Ctx c, Wd wd)
    {
        if (wd.Damage + wd.Damage2 == 0) return;
        if (wd.Damage2 == 0)
            wd.Damage = Gvg(c, wd, CalcDamage(c, wd, wd.Damage));
        else if (wd.Damage == 0)
            wd.Damage2 = Gvg(c, wd, CalcDamage(c, wd, wd.Damage2));
        else
        {
            wd.Damage = Gvg(c, wd, CalcDamage(c, wd, wd.Damage));
            wd.Damage2 = Gvg(c, wd, CalcDamage(c, wd, wd.Damage2));
            if (wd.Damage > 1 && wd.Damage2 < 1) wd.Damage2 = 1;
        }
    }

    /// <summary>battle_calc_gvg_damage on GvG / WoE maps (battle.cpp:5130-5148; Battle/WoeBattle.cs).</summary>
    private static long Gvg(Ctx c, Wd wd, long damage) => WoeBattle.GvgDamage(c.Src.Unit, c.Target.Unit, damage, c.SkillId, wd.Flag, c.Data);

    /// <summary>battle_calc_damage without status changes, pk_mode, ksprotection or cells.</summary>
    // Ported from rathena src/map/battle.cpp:1668-2065 (commit 1c33058), GPL-3.0
    private static long CalcDamage(Ctx c, Wd wd, long damage)
    {
        if (damage == 0) return 0;
        damage = ItemDefense.NoDamage(c.Target, damage, wd.Flag); // bNoWeaponDamage (battle.cpp:1685-1699)
        if (damage == 0) return 0;
        var smd = c.Cfg("skill_min_damage", 2 | 4);
        if (smd != 0 && damage > 0 && damage < wd.Div)
        {
            if (((wd.Flag & BfWeapon) != 0 && (smd & 1) != 0)
                || ((wd.Flag & BfMagic) != 0 && (smd & 2) != 0)
                || ((wd.Flag & BfMisc) != 0 && (smd & 4) != 0))
                damage = wd.Div;
        }
        damage = StatusDamage.Increase(c.Src, c.Target, damage, c.SkillId, wd.Flag); // tsc damage increasing effects (Lex Aeterna)
        // Green Aura MVPs and anything else with mob_db DamageTaken
        if (c.Target.Type == BlType.Mob && c.Target.DamageTaken != 100)
            damage = Math.Max(damage * c.Target.DamageTaken / 100, 1);
        // battle_status_block_damage SC_WEAPONBLOCKING (battle.cpp:1428-1434, Skills/GuillotineCrossSkills.cs)
        if (c.Target.Unit is { } wbTarget && Skills.GuillotineCrossSkills.WeaponBlocking(c.Src.Unit, wbTarget, wd.Flag))
        {
            wd.DmgLv = DamageLevel.Block;
            return 0;
        }
        // battle_status_block_damage SC_LIGHTNINGWALK (battle.cpp:1572-1581): ATK_DEF with no damage
        if (c.Target.Unit is { } lwTarget && Skills.ThirdJobExtras.BlockRanged(c.Src.Unit, lwTarget, wd.Flag, c.Rnd))
        {
            wd.DmgLv = DamageLevel.Def;
            return 0;
        }
        // battle_status_block_damage: Kyrie Eleison, Safety Wall and Pneuma (Battle/StatusDamage.cs)
        // the element for SC_IMMUNE_PROPERTY_*: the left hand's when the right one is neutral and the left is not (battle.cpp:1306-1311)
        var blockEle = c.S.Rhw.Ele == EleNeutral && c.S.Lhw.Ele > c.S.Rhw.Ele ? WeaponElement(c, left: true) : WeaponElement(c, left: false);
        if (c.Target.Unit is { } blockTarget && StatusDamage.Block(blockTarget, wd.Flag, ref damage, c.SkillId, c.Src.Unit, c.SkillLv, blockEle))
        {
            wd.DmgLv = DamageLevel.Block;
            return 0;
        }
        // SC_AUTOGUARD (ATK_MISS) and SC_DEFENDER (Battle/StatusDamage.cs)
        if (c.Target.Unit is { } guardTarget && c.Src.Unit is { } guardSrc && StatusDamage.AutoGuard(guardSrc, guardTarget, wd.Flag, c.SkillId, c.SkillLv, c.Rnd))
        {
            wd.DmgLv = DamageLevel.Miss;
            return 0;
        }
        // SC_PARRYING (battle.cpp:1590-1594)
        if (c.Target.Unit is { } parryTarget && Skills.LordKnightSkills.Parry(parryTarget, wd.Flag, c.SkillId, c.Rnd)) return 0;
        if (damage > 0 && c.Target.Unit is { } brTarget && Skills.NpcStatusSkills.Barrier(brTarget)) return wd.Div; // SC_BARRIER (battle.cpp:1729-1730)
        if (c.Target.Unit is { } defTarget) damage = StatusDamage.Reduce(defTarget, wd.Flag, damage, c.SkillId, c.Src.Unit, c.Rnd);
        Skills.ThirdJobExtras.OnWeaponDamaged(c.Target.Unit, wd.Flag, c.Rnd); // SC_GT_ENERGYGAIN (battle.cpp:1940-1947)
        damage = Skills.ThirdJobExtras.WeaponDamage(c.Src.Unit, c.Target.Unit, damage, wd.Flag, c.Rnd); // SC__DEADLYINFECT, SC_POISONINGWEAPON (battle.cpp:1956-1957, 1988-1996)
        Skills.ThirdJobHooks2.OnDamage(c.Target.Unit, WeaponElement(c, false), wd.Flag); // Mado heat, rage counters (battle.cpp:1937-1938, 2033-2035)
        damage = Skills.ThirdJobHooks2.SourceSkillDamage(c.Src.Unit, c.SkillId, damage); // SC_BREAKINGLIMIT (battle.cpp:1965-1979)
        damage = Skills.ThirdJobHooks2.SourceDamage(c.Src.Unit, damage, wd.Flag, c.Rnd); // SC_BLOODSUCKER, SC_DANCEWITHWUG on the attacker (battle.cpp:1983-2011)
        return damage;
    }

    /// <summary>ATK_RATE(damage, damage2, a).</summary>
    // Ported from rathena src/map/battle.cpp:3550 (commit 1c33058), GPL-3.0
    private static void AtkRate(Ctx c, Wd wd, long rate)
    {
        wd.Damage = wd.Damage * rate / 100;
        if (IsLeftHanded(c)) wd.Damage2 = wd.Damage2 * rate / 100;
    }

    private static int Idx(int v, int max) => v >= 0 && v < max ? v : 0;

    /// <summary>status_data.class_ (e_aegis_monsterclass): CLASS_NORMAL for players.</summary>
    private static int AegisClass(BattleUnit u) => u.Unit is Units.Mob m ? (int)m.Data.Class : 0;

    /// <summary>status_get_class: the mob id or the player's job.</summary>
    private static int ClassId(BattleUnit u) => u.Unit is Units.Mob m ? m.Data.Id : u.Player?.Character.Class ?? 0;

    /// <summary>ATK_ADDRATE on damage and RE_ALLATK_ADDRATE on the RE ATK parts (battle.cpp:3564).</summary>
    private static void SkillAtkAddRate(Ctx c, Wd wd, int rate)
    {
        AtkAddRate(c, wd, rate);
        wd.StatusAtk += wd.StatusAtk * rate / 100; wd.StatusAtk2 += wd.StatusAtk2 * rate / 100;
        wd.WeaponAtk += wd.WeaponAtk * rate / 100; wd.WeaponAtk2 += wd.WeaponAtk2 * rate / 100;
        wd.EquipAtk += wd.EquipAtk * rate / 100; wd.EquipAtk2 += wd.EquipAtk2 * rate / 100;
        wd.MasteryAtk += wd.MasteryAtk * rate / 100; wd.MasteryAtk2 += wd.MasteryAtk2 * rate / 100;
    }

    /// <summary>sd->spiritcharm of the attacker when they are earth charms (CHARM_TYPE_LAND).</summary>
    private static int EarthCharms(Ctx c) => c.Pc is { } p && Skills.SpiritCharms.Type(p) == Skills.SpiritCharms.TypeLand ? Skills.SpiritCharms.Count(p) : 0;

    /// <summary>
    /// The first lines of battle_attack_sc_bonus: earth charms on the weapon ATK, and the statuses that add to the equip ATK in
    /// Renewal (not to the status ATK, which counts twice): Drum on the Battlefield, Madness Canceller, Gatling Fever; Magical
    /// Bullet's MATK on the weapon ATK, Arclouse Dash. SC_DANCEWITHWUG counts for nothing here (battle_calc_chorusbonus is 0).
    /// </summary>
    // Ported from rathena src/map/battle.cpp:4543-4574, 4655-4660 (commit 1c33058), GPL-3.0
    private static void EquipAtkStatuses(Ctx c, Wd wd)
    {
        if (EarthCharms(c) is var charms and > 0)
        {
            wd.WeaponAtk += wd.WeaponAtk * 15 * charms / 100;
            if (IsLeftHanded(c)) wd.WeaponAtk2 += wd.WeaponAtk2 * 15 * charms / 100;
        }
        if (c.Src.Unit?.Sc is not { Empty: false } sc) return;
        var equip = Skills.BardSkills.EquipAtk(sc) + Skills.GunslingerSkills.EquipAtk(sc);
        if (equip != 0)
        {
            wd.EquipAtk += equip;
            if (IsLeftHanded(c)) wd.EquipAtk2 += equip;
        }
        if (Skills.GunslingerSkills.MagicalBulletAtk(sc, c.S, c.T, c.Rnd) is var mb and > 0)
        {
            wd.WeaponAtk += mb;
            if (IsLeftHanded(c)) wd.WeaponAtk2 += mb;
        }
        if ((wd.Flag & (BfLong | BfMagic)) == BfLong && sc.Get(Skills.SummonerSc.ArclouseDash) is { Val4: > 0 } ad) SkillAtkAddRate(c, wd, ad.Val4);
    }

    /// <summary>ATK_ADDRATE(damage, damage2, rate).</summary>
    private static void AtkAddRate(Ctx c, Wd wd, int rate)
    {
        if (rate == 0) return;
        wd.Damage += wd.Damage * rate / 100;
        if (IsLeftHanded(c)) wd.Damage2 += wd.Damage2 * rate / 100;
    }

    // Ported from rathena src/map/battle.cpp:3361-3371 (attack_ignores_def) (commit 1c33058), GPL-3.0
    /// <summary>is_attack_piercing: MO_INVESTIGATE / RL_MASS_SPIRAL, or the hand's def_ratio_atk_ele/race/class bitmasks.</summary>
    // Ported from rathena src/map/battle.cpp:3165-3203 (commit 1c33058), GPL-3.0
    private static bool IsPiercing(Ctx c, bool left)
    {
        if (c.SkillId is Skills.SkillIds.MO_INVESTIGATE or Skills.RebellionSkills.RL_MASS_SPIRAL) return true;
        if (!c.Sd || c.SkillId is 368 /* PA_SACRIFICE */ or Skills.SkillIds.CR_GRANDCROSS or Skills.SkillIds.NPC_GRANDDARKNESS
            or Skills.PaladinSkills.PA_SHIELDCHAIN or Skills.KagerouOboroSkills.KO_HAPPOKUNAI) return false;
        int ele = c.Target.DefElement, race = c.Target.Race, cls = AegisClass(c.Target);
        static bool Hit(WeaponBonus w, int ele, int race, int cls) =>
            (w.DefRatioAtkEle & (1 << ele)) != 0 || (w.DefRatioAtkEle & (1 << BonusDims.EleAll)) != 0
            || (w.DefRatioAtkRace & (1 << race)) != 0 || (w.DefRatioAtkRace & (1 << BonusDims.RcAll)) != 0
            || (w.DefRatioAtkClass & (1 << cls)) != 0 || (w.DefRatioAtkClass & (1 << BonusDims.ClassAll)) != 0;
        var b = c.S.Bonus;
        if (!left && Hit(b.RightWeapon, ele, race, cls)) return true;
        if (Hit(b.LeftWeapon, ele, race, cls))
        {
            // Pass effect onto right hand if configured so
            if (c.Cfg("left_cardfix_to_right", 1) != 0 && IsRightHanded(c)) return !left;
            return left;
        }
        return false;
    }

    /// <summary>attack_ignores_def for skill_id 0: the ignore_def_ele/race/class bitmasks of the hand.</summary>
    private static bool IgnoresDef(Ctx c, bool left)
    {
        if (c.Src.Unit?.Sc.Has(Skills.TaekwonSc.Fusion) == true) return true; // SC_FUSION (battle.cpp:3340-3341)
        if (Skills.ExpandedJobHooks.IgnoresDef(c.Src.Player, c.Skill)) return true; // battle.cpp:3350-3358, NK_IGNOREDEFENSE (3383)
        if (!c.Sd) return false;
        var w = left ? c.S.Bonus.LeftWeapon : c.S.Bonus.RightWeapon;
        int ele = c.Target.DefElement, race = c.Target.Race, cls = AegisClass(c.Target);
        return (w.IgnoreDefEle & (1 << ele)) != 0 || (w.IgnoreDefEle & (1 << BonusDims.EleAll)) != 0
            || (w.IgnoreDefRace & (1 << race)) != 0 || (w.IgnoreDefRace & (1 << BonusDims.RcAll)) != 0
            || (w.IgnoreDefClass & (1 << cls)) != 0 || (w.IgnoreDefClass & (1 << BonusDims.ClassAll)) != 0;
    }

    private static bool FlagMatches(int bonusFlag, int flag) =>
        (bonusFlag & flag & BonusDims.BfWeaponMask) != 0 && (bonusFlag & flag & BonusDims.BfRangeMask) != 0 && (bonusFlag & flag & BonusDims.BfSkillMask) != 0;

    /// <summary>APPLY_CARDFIX: base 1000, the reduction or increase rounded down.</summary>
    private static long ApplyCardFix(long damage, int fix) => damage - damage * (1000 - Math.Max(0, fix)) / 1000;

    // Ported from rathena src/map/battle.cpp:769-806, 940-1124 (battle_calc_cardfix, BF_WEAPON) (commit 1c33058), GPL-3.0
    /// <summary>
    /// battle_calc_cardfix(BF_WEAPON, ...): the change to <paramref name="damage"/>. left&amp;2 = attacker cards only,
    /// left&amp;1 = left hand. battle_calc_cardfix_debuff (status changes) is not ported.
    /// </summary>
    private static long CardFix(Ctx c, long damage, int left, int flag, bool ignoreElement, int rhEle, int lhEle)
    {
        if (damage == 0) return 0;
        var original = damage;
        var cardfix = 1000;
        if (c.Src.Type == BlType.Mob && c.Cfg("cardfix_monster_physical", 1) != 0)
        {
            flag |= BfWeapon;
            flag &= ~BfMagic;
        }
        var tRace = Idx(c.Target.Race, BonusDims.RcMax);
        var tEle = Idx(c.Target.DefElement, BonusDims.EleMax);
        var tSize = Idx(c.Target.Size, BonusDims.SzMax);
        var tClass = Idx(AegisClass(c.Target), BonusDims.ClassMax);
        const int rcAll = BonusDims.RcAll, eleAll = BonusDims.EleAll, szAll = BonusDims.SzAll, classAll = BonusDims.ClassAll;

        if (c.Sd && (left & 2) != 0)
        {
            // Affected by attacker ATK bonuses
            var sd = c.S.Bonus;
            var rw = sd.RightWeapon;
            var lw = sd.LeftWeapon;
            var cardfixL = 1000; // int16 cardfix_
            if (IsSkillUsingArrow(c))
            {
                // Ranged attack (sd->state.arrow_atk)
                cardfix = cardfix * (100 + rw.AddRace[tRace] + sd.ArrowAddRace[tRace] + rw.AddRace[rcAll] + sd.ArrowAddRace[rcAll]) / 100;
                if (!ignoreElement)
                {
                    var eleFix = rw.AddEle[tEle] + sd.ArrowAddEle[tEle] + rw.AddEle[eleAll] + sd.ArrowAddEle[eleAll];
                    foreach (var it in rw.AddEle2)
                        if ((it.Key == eleAll || it.Key == tEle) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                    cardfix = cardfix * (100 + eleFix) / 100;
                }
                cardfix = cardfix * (100 + rw.AddSize[tSize] + sd.ArrowAddSize[tSize] + rw.AddSize[szAll] + sd.ArrowAddSize[szAll]) / 100;
                var race2Fix = 0;
                foreach (var r2 in MagicCardFix.Race2(c.Target.Unit)) race2Fix += rw.AddRace2[r2];
                cardfix = cardfix * (100 + race2Fix) / 100; // battle.cpp:964-968
                cardfix = cardfix * (100 + rw.AddClass[tClass] + sd.ArrowAddClass[tClass] + rw.AddClass[classAll] + sd.ArrowAddClass[classAll]) / 100;
            }
            else if (c.Cfg("left_cardfix_to_right", 1) == 0)
            {
                // Right-handed weapon
                cardfix = cardfix * (100 + rw.AddRace[tRace] + rw.AddRace[rcAll]) / 100;
                if (!ignoreElement)
                {
                    var eleFix = rw.AddEle[tEle] + rw.AddEle[eleAll];
                    foreach (var it in rw.AddEle2)
                        if ((it.Key == eleAll || it.Key == tEle) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                    cardfix = cardfix * (100 + eleFix) / 100;
                }
                cardfix = cardfix * (100 + rw.AddSize[tSize] + rw.AddSize[szAll]) / 100;
                foreach (var r2 in MagicCardFix.Race2(c.Target.Unit)) cardfix = cardfix * (100 + rw.AddRace2[r2]) / 100; // battle.cpp:993-994
                cardfix = cardfix * (100 + rw.AddClass[tClass] + rw.AddClass[classAll]) / 100;
                if ((left & 1) != 0)
                {
                    // Left-handed weapon
                    cardfixL = (short)(cardfixL * (100 + lw.AddRace[tRace] + lw.AddRace[rcAll]) / 100);
                    if (!ignoreElement)
                    {
                        var eleFixL = lw.AddEle[tEle] + lw.AddEle[eleAll];
                        foreach (var it in lw.AddEle2)
                            if ((it.Key == eleAll || it.Key == tEle) && FlagMatches(it.Flag, flag)) eleFixL += it.Rate;
                        cardfixL = (short)(cardfixL * (100 + eleFixL) / 100);
                    }
                    cardfixL = (short)(cardfixL * (100 + lw.AddSize[tSize] + lw.AddSize[szAll]) / 100);
                    foreach (var r2 in MagicCardFix.Race2(c.Target.Unit)) cardfixL = (short)(cardfixL * (100 + lw.AddRace2[r2]) / 100); // battle.cpp:1014-1015
                    cardfixL = (short)(cardfixL * (100 + lw.AddClass[tClass] + lw.AddClass[classAll]) / 100);
                }
            }
            else
            {
                // Calculates right & left hand weapon as unity (left_cardfix_to_right, rathena default yes)
                var eleFix = rw.AddEle[tEle] + lw.AddEle[tEle] + rw.AddEle[eleAll] + lw.AddEle[eleAll];
                foreach (var it in rw.AddEle2)
                    if ((it.Key == eleAll || it.Key == tEle) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                foreach (var it in lw.AddEle2)
                    if ((it.Key == eleAll || it.Key == tEle) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                cardfix = cardfix * (100 + eleFix) / 100;
                cardfix = cardfix * (100 + rw.AddRace[tRace] + lw.AddRace[tRace] + rw.AddRace[rcAll] + lw.AddRace[rcAll]) / 100;
                cardfix = cardfix * (100 + rw.AddSize[tSize] + lw.AddSize[tSize] + rw.AddSize[szAll] + lw.AddSize[szAll]) / 100;
                foreach (var r2 in MagicCardFix.Race2(c.Target.Unit))
                    cardfix = cardfix * (100 + rw.AddRace2[r2] + lw.AddRace2[r2]) / 100; // battle.cpp:1050-1051
                cardfix = cardfix * (100 + rw.AddClass[tClass] + lw.AddClass[tClass] + rw.AddClass[classAll] + lw.AddClass[classAll]) / 100;
            }
            var tId = ClassId(c.Target);
            foreach (var it in rw.AddDmg)
                if (it.Id == tId) { cardfix = cardfix * (100 + it.Val) / 100; break; }
            if ((left & 1) != 0)
                foreach (var it in lw.AddDmg)
                    if (it.Id == tId) { cardfixL = (short)(cardfixL * (100 + it.Val) / 100); break; }
            damage = ApplyCardFix(damage, (left & 1) != 0 ? cardfixL : cardfix);
        }
        else if (c.Tsd && (left & 2) == 0)
        {
            // Affected by target DEF bonuses
            var tsd = c.T.Bonus;
            if (!ignoreElement)
            {
                var rh = Idx(rhEle, BonusDims.EleMax);
                var eleFix = tsd.SubEle[rh] + tsd.SubEle[eleAll] + tsd.SubEleScript[rh] + tsd.SubEleScript[eleAll];
                foreach (var it in tsd.SubEle2)
                    if ((it.Key == eleAll || it.Key == rh) && FlagMatches(it.Flag, flag)) eleFix += it.Rate;
                cardfix = cardfix * (100 - eleFix) / 100;
                if ((left & 1) != 0 && lhEle != rhEle)
                {
                    var lh = Idx(lhEle, BonusDims.EleMax);
                    var eleFixL = tsd.SubEle[lh] + tsd.SubEle[eleAll] + tsd.SubEleScript[lh] + tsd.SubEleScript[eleAll];
                    foreach (var it in tsd.SubEle2)
                        if ((it.Key == eleAll || it.Key == lh) && FlagMatches(it.Flag, flag)) eleFixL += it.Rate;
                    cardfix = cardfix * (100 - eleFixL) / 100;
                }
                var sDefEle = Idx(c.Src.DefElement, BonusDims.EleMax); // s_defele = status_get_element(src) when tsd
                cardfix = cardfix * (100 - tsd.SubDefEle[sDefEle] - tsd.SubDefEle[eleAll]) / 100;
            }
            var sSize = Idx(c.Src.Size, BonusDims.SzMax);
            var sRace = Idx(c.Src.Race, BonusDims.RcMax);
            var sClass = Idx(AegisClass(c.Src), BonusDims.ClassMax);
            cardfix = cardfix * (100 - tsd.SubSize[sSize] - tsd.SubSize[szAll]) / 100;
            cardfix = cardfix * (100 - tsd.WeaponSubSize[sSize] - tsd.WeaponSubSize[szAll]) / 100;
            var race2Fix = 0; // subrace2 of the attacker's race2 (battle.cpp:1126-1128)
            foreach (var r2 in MagicCardFix.Race2(c.Src.Unit)) race2Fix += tsd.SubRace2[r2];
            cardfix = cardfix * (100 - race2Fix) / 100;
            var raceFix = tsd.SubRace[sRace] + tsd.SubRace[rcAll];
            foreach (var it in tsd.SubRace3)
                if ((it.Key == rcAll || it.Key == sRace) && FlagMatches(it.Flag, flag)) raceFix += it.Rate;
            cardfix = cardfix * (100 - raceFix) / 100;
            cardfix = cardfix * (100 - tsd.SubClass[sClass] - tsd.SubClass[classAll]) / 100;
            var sId = ClassId(c.Src);
            foreach (var it in tsd.AddDef)
                if (it.Id == sId) { cardfix = cardfix * (100 - it.Val) / 100; break; }
            if ((flag & BfShort) != 0) cardfix = cardfix * (100 - tsd.NearAttackDefRate) / 100;
            else cardfix = cardfix * (100 - tsd.LongAttackDefRate) / 100; // BF_LONG
            if (c.Target.Unit?.Sc.Get(275) is { } defRate) cardfix = cardfix * (100 - defRate.Val1) / 100; // SC_DEF_RATE (battle.cpp:1151-1152)
            damage = ApplyCardFix(damage, cardfix);
        }
        // Custom on BF_WEAPON to follow the magic debuffs (battle.cpp:1155-1160): SC_MAGIC_POISON and the rest
        if (!ignoreElement && c.Target.Unit is { Sc.Empty: false } tu
            && (Skills.SorcererSkills.CardfixDebuff(tu.Sc, rhEle, 1000) - 1000) / 10 is var debuff and not 0)
            damage = ApplyCardFix(damage, 1000 * (100 + (int)debuff) / 100);
        return damage - original;
    }
}
