// Item bonuses (rathena bonus, bonus2 .. bonus5). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.cpp: PC_BONUS_CHK_* 3099-3111, pc_bonus_addele 3516-3552, pc_bonus_regen 3554-3566,
//     pc_bonus_subele 3574-3610, pc_bonus_subrace 3617-3650, pc_bonus_itembonus 3657-3677,
//     pc_bonus_addvanish 3684-3718, pc_bonus 3725-4488, pc_bonus2 4498-5154, pc_bonus3 5164-5296,
//     pc_bonus4 5305-5378, pc_bonus5 5388-5428;
//   src/map/pc.hpp: struct weapon_data 256-287, s_indexed_bonus 561-604, the vectors 606-618,
//     the race tables 621-630, struct s_bonus 632-679, the rate fields 681-685, e_lr_flag 124-129;
//   src/map/map.hpp: enum _sp 498-584 (SpType below), e_element, e_race, e_race2 (RC2_MAX);
//   src/map/mob.hpp: e_size (SZ_MAX), e_aegis_monsterclass (CLASS_MAX).
// The fields keep rathena's meaning; StatusCalcPort reads them the way status_calc_pc_sub does and
// WeaponAttack the way battle_calc_cardfix and battle_calc_weapon_attack do.
//
// Left out (listed so a test or report can name them):
//  - bonuses that need the skill or status-change database (M6) are recorded as they come, without
//    rathena's checks: bAutoSpell*, bAddEff* (pc_bonus_autospell, pc_bonus_addeff: skill_get_inf,
//    SC range check), bAddEffOnSkill; skill-keyed lists (bSkillAtk ...) keep the skill name when a
//    script gives one, because there is no skill_name2id yet;
//  - bAddItemHealRate / bAddItemSPHealRate do not check item_db.exists, item group bonuses do not check
//    itemdb_group.exists (no item groups yet);
//  - current_equip_card_id in autospell entries;
//  - MAX_PC_BONUS (the per-list limit of 50 with its warning).
using RoServer.Core.Data;

namespace RoServer.Core.Status;

/// <summary>map.hpp enum _sp: parameter and bonus numbers (bStr = SP_STR, ...).</summary>
public static class SpType
{
    public const int SP_SPEED = 0, SP_BASEEXP = 1, SP_JOBEXP = 2, SP_KARMA = 3, SP_MANNER = 4, SP_HP = 5, SP_MAXHP = 6, SP_SP = 7;
    public const int SP_MAXSP = 8, SP_STATUSPOINT = 9, SP_BASELEVEL = 11, SP_SKILLPOINT = 12, SP_STR = 13, SP_AGI = 14, SP_VIT = 15;
    public const int SP_INT = 16, SP_DEX = 17, SP_LUK = 18, SP_CLASS = 19, SP_ZENY = 20, SP_SEX = 21, SP_NEXTBASEEXP = 22, SP_NEXTJOBEXP = 23;
    public const int SP_WEIGHT = 24, SP_MAXWEIGHT = 25;
    public const int SP_USTR = 32, SP_UAGI = 33, SP_UVIT = 34, SP_UINT = 35, SP_UDEX = 36, SP_ULUK = 37;
    public const int SP_ATK1 = 41, SP_ATK2 = 42, SP_MATK1 = 43, SP_MATK2 = 44, SP_DEF1 = 45, SP_DEF2 = 46, SP_MDEF1 = 47;
    public const int SP_MDEF2 = 48, SP_HIT = 49, SP_FLEE1 = 50, SP_FLEE2 = 51, SP_CRITICAL = 52, SP_ASPD = 53, SP_JOBLEVEL = 55;
    public const int SP_UPPER = 56, SP_PARTNER = 57, SP_CART = 58, SP_FAME = 59, SP_UNBREAKABLE = 60;
    public const int SP_POW = 219, SP_STA = 220, SP_WIS = 221, SP_SPL = 222, SP_CON = 223, SP_CRT = 224;
    public const int SP_PATK = 225, SP_SMATK = 226, SP_RES = 227, SP_MRES = 228, SP_HPLUS = 229, SP_CRATE = 230;
    public const int SP_TRAITPOINT = 231, SP_AP = 232, SP_MAXAP = 233;

    public const int SP_ATTACKRANGE = 1000, SP_ATKELE = 1001, SP_DEFELE = 1002;
    public const int SP_CASTRATE = 1003, SP_MAXHPRATE = 1004, SP_MAXSPRATE = 1005, SP_SPRATE = 1006;
    public const int SP_ADDELE = 1007, SP_ADDRACE = 1008, SP_ADDSIZE = 1009, SP_SUBELE = 1010, SP_SUBRACE = 1011;
    public const int SP_ADDEFF = 1012, SP_RESEFF = 1013;
    public const int SP_BASE_ATK = 1014, SP_ASPD_RATE = 1015, SP_HP_RECOV_RATE = 1016, SP_SP_RECOV_RATE = 1017, SP_SPEED_RATE = 1018;
    public const int SP_CRITICAL_DEF = 1019, SP_NEAR_ATK_DEF = 1020, SP_LONG_ATK_DEF = 1021;
    public const int SP_DOUBLE_RATE = 1022, SP_DOUBLE_ADD_RATE = 1023, SP_SKILL_HEAL = 1024, SP_MATK_RATE = 1025;
    public const int SP_IGNORE_DEF_ELE = 1026, SP_IGNORE_DEF_RACE = 1027;
    public const int SP_ATK_RATE = 1028, SP_SPEED_ADDRATE = 1029, SP_SP_REGEN_RATE = 1030;
    public const int SP_MAGIC_ATK_DEF = 1031, SP_MISC_ATK_DEF = 1032;
    public const int SP_IGNORE_MDEF_ELE = 1033, SP_IGNORE_MDEF_RACE = 1034;
    public const int SP_MAGIC_ADDELE = 1035, SP_MAGIC_ADDRACE = 1036, SP_MAGIC_ADDSIZE = 1037;
    public const int SP_PERFECT_HIT_RATE = 1038, SP_PERFECT_HIT_ADD_RATE = 1039, SP_CRITICAL_RATE = 1040, SP_GET_ZENY_NUM = 1041, SP_ADD_GET_ZENY_NUM = 1042;
    public const int SP_ADD_DAMAGE_CLASS = 1043, SP_ADD_MAGIC_DAMAGE_CLASS = 1044, SP_ADD_DEF_MONSTER = 1045, SP_ADD_MDEF_MONSTER = 1046;
    public const int SP_ADD_MONSTER_DROP_ITEM = 1047, SP_DEF_RATIO_ATK_ELE = 1048, SP_DEF_RATIO_ATK_RACE = 1049, SP_UNBREAKABLE_GARMENT = 1050;
    public const int SP_HIT_RATE = 1051, SP_FLEE_RATE = 1052, SP_FLEE2_RATE = 1053, SP_DEF_RATE = 1054, SP_DEF2_RATE = 1055, SP_MDEF_RATE = 1056, SP_MDEF2_RATE = 1057;
    public const int SP_SPLASH_RANGE = 1058, SP_SPLASH_ADD_RANGE = 1059, SP_AUTOSPELL = 1060, SP_HP_DRAIN_RATE = 1061, SP_SP_DRAIN_RATE = 1062;
    public const int SP_SHORT_WEAPON_DAMAGE_RETURN = 1063, SP_LONG_WEAPON_DAMAGE_RETURN = 1064, SP_WEAPON_COMA_ELE = 1065, SP_WEAPON_COMA_RACE = 1066;
    public const int SP_ADDEFF2 = 1067, SP_BREAK_WEAPON_RATE = 1068, SP_BREAK_ARMOR_RATE = 1069, SP_ADD_STEAL_RATE = 1070;
    public const int SP_MAGIC_DAMAGE_RETURN = 1071, SP_ALL_STATS = 1073, SP_AGI_VIT = 1074, SP_AGI_DEX_STR = 1075, SP_PERFECT_HIDE = 1076;
    public const int SP_NO_KNOCKBACK = 1077, SP_CLASSCHANGE = 1078;
    public const int SP_HP_DRAIN_VALUE = 1079, SP_SP_DRAIN_VALUE = 1080;
    public const int SP_WEAPON_ATK = 1081, SP_WEAPON_DAMAGE_RATE = 1082;
    public const int SP_DELAYRATE = 1083, SP_HP_DRAIN_VALUE_RACE = 1084, SP_SP_DRAIN_VALUE_RACE = 1085;
    public const int SP_IGNORE_MDEF_RACE_RATE = 1086, SP_IGNORE_DEF_RACE_RATE = 1087, SP_SKILL_HEAL2 = 1088, SP_ADDEFF_ONSKILL = 1089;
    public const int SP_ADD_HEAL_RATE = 1090, SP_ADD_HEAL2_RATE = 1091, SP_EQUIP_ATK = 1092;
    public const int SP_PATK_RATE = 1093, SP_SMATK_RATE = 1094, SP_RES_RATE = 1095, SP_MRES_RATE = 1096, SP_HPLUS_RATE = 1097, SP_CRATE_RATE = 1098, SP_ALL_TRAIT_STATS = 1099, SP_MAXAPRATE = 1100;

    public const int SP_RESTART_FULL_RECOVER = 2000, SP_NO_CASTCANCEL = 2001, SP_NO_SIZEFIX = 2002, SP_NO_MAGIC_DAMAGE = 2003, SP_NO_WEAPON_DAMAGE = 2004, SP_NO_GEMSTONE = 2005;
    public const int SP_NO_CASTCANCEL2 = 2006, SP_NO_MISC_DAMAGE = 2007, SP_UNBREAKABLE_WEAPON = 2008, SP_UNBREAKABLE_ARMOR = 2009, SP_UNBREAKABLE_HELM = 2010;
    public const int SP_UNBREAKABLE_SHIELD = 2011, SP_LONG_ATK_RATE = 2012;
    public const int SP_CRIT_ATK_RATE = 2013, SP_CRITICAL_ADDRACE = 2014, SP_NO_REGEN = 2015, SP_ADDEFF_WHENHIT = 2016, SP_AUTOSPELL_WHENHIT = 2017;
    public const int SP_SKILL_ATK = 2018, SP_UNSTRIPABLE = 2019, SP_AUTOSPELL_ONSKILL = 2020;
    public const int SP_SP_GAIN_VALUE = 2021, SP_HP_REGEN_RATE = 2022, SP_HP_LOSS_RATE = 2023, SP_ADDRACE2 = 2024, SP_HP_GAIN_VALUE = 2025;
    public const int SP_SUBSIZE = 2026, SP_HP_DRAIN_VALUE_CLASS = 2027, SP_ADD_ITEM_HEAL_RATE = 2028, SP_SP_DRAIN_VALUE_CLASS = 2029, SP_EXP_ADDRACE = 2030;
    public const int SP_SP_GAIN_RACE = 2031, SP_SUBRACE2 = 2032, SP_UNBREAKABLE_SHOES = 2033;
    public const int SP_UNSTRIPABLE_WEAPON = 2034, SP_UNSTRIPABLE_ARMOR = 2035, SP_UNSTRIPABLE_HELM = 2036, SP_UNSTRIPABLE_SHIELD = 2037;
    public const int SP_INTRAVISION = 2038, SP_ADD_MONSTER_DROP_ITEMGROUP = 2039, SP_SP_LOSS_RATE = 2040;
    public const int SP_ADD_SKILL_BLOW = 2041, SP_SP_VANISH_RATE = 2042, SP_MAGIC_SP_GAIN_VALUE = 2043, SP_MAGIC_HP_GAIN_VALUE = 2044, SP_ADD_MONSTER_ID_DROP_ITEM = 2045;
    public const int SP_EMATK = 2046, SP_COMA_CLASS = 2047, SP_COMA_RACE = 2048, SP_SKILL_USE_SP_RATE = 2049;
    public const int SP_SKILL_COOLDOWN = 2050, SP_SKILL_FIXEDCAST = 2051, SP_SKILL_VARIABLECAST = 2052, SP_FIXCASTRATE = 2053, SP_VARCASTRATE = 2054;
    public const int SP_SKILL_USE_SP = 2055, SP_MAGIC_ATK_ELE = 2056, SP_ADD_FIXEDCAST = 2057, SP_ADD_VARIABLECAST = 2058;
    public const int SP_SET_DEF_RACE = 2059, SP_SET_MDEF_RACE = 2060, SP_HP_VANISH_RATE = 2061;
    public const int SP_IGNORE_DEF_CLASS = 2062, SP_DEF_RATIO_ATK_CLASS = 2063, SP_ADDCLASS = 2064, SP_SUBCLASS = 2065, SP_MAGIC_ADDCLASS = 2066;
    public const int SP_WEAPON_COMA_CLASS = 2067, SP_IGNORE_MDEF_CLASS_RATE = 2068, SP_EXP_ADDCLASS = 2069, SP_ADD_CLASS_DROP_ITEM = 2070;
    public const int SP_ADD_CLASS_DROP_ITEMGROUP = 2071, SP_ADDMAXWEIGHT = 2072, SP_ADD_ITEMGROUP_HEAL_RATE = 2073;
    public const int SP_HP_VANISH_RACE_RATE = 2074, SP_SP_VANISH_RACE_RATE = 2075, SP_ABSORB_DMG_MAXHP = 2076, SP_SUB_SKILL = 2077, SP_SUBDEF_ELE = 2078;
    public const int SP_STATE_NORECOVER_RACE = 2079, SP_CRITICAL_RANGEATK = 2080, SP_MAGIC_ADDRACE2 = 2081, SP_IGNORE_MDEF_RACE2_RATE = 2082;
    public const int SP_WEAPON_ATK_RATE = 2083, SP_WEAPON_MATK_RATE = 2084, SP_DROP_ADDRACE = 2085, SP_DROP_ADDCLASS = 2086, SP_NO_MADO_FUEL = 2087;
    public const int SP_IGNORE_DEF_CLASS_RATE = 2088, SP_REGEN_PERCENT_HP = 2089, SP_REGEN_PERCENT_SP = 2090, SP_SKILL_DELAY = 2091, SP_NO_WALK_DELAY = 2092;
    public const int SP_LONG_SP_GAIN_VALUE = 2093, SP_LONG_HP_GAIN_VALUE = 2094, SP_SHORT_ATK_RATE = 2095, SP_MAGIC_SUBSIZE = 2096, SP_CRIT_DEF_RATE = 2097;
    public const int SP_MAGIC_SUBDEF_ELE = 2098, SP_REDUCE_DAMAGE_RETURN = 2099, SP_ADD_ITEM_SPHEAL_RATE = 2100, SP_ADD_ITEMGROUP_SPHEAL_RATE = 2101;
    public const int SP_WEAPON_SUBSIZE = 2102, SP_ABSORB_DMG_MAXHP2 = 2103;
    public const int SP_SP_IGNORE_RES_RACE_RATE = 2104, SP_SP_IGNORE_MRES_RACE_RATE = 2105, SP_EMATK_HIDDEN = 2106, SP_SKILL_RATIO = 2107;
    public const int SP_NON_CRIT_ATK_RATE = 2108;
}

/// <summary>pc_bonus .. pc_bonus5 on a status being calculated.</summary>
public static class BonusPort
{
    private const int ParamStr = 0, ParamPow = 6;
    // pc.hpp EQP_* groups used by the unbreakable/unstripable bonuses
    private const int EqpWeapon = 0x000002, EqpArmor = 0x000010, EqpShield = 0x000020, EqpGarment = 0x000004, EqpShoes = 0x000040;
    private const int EqpHelm = 0x000001 | 0x000100 | 0x000200; // EQP_HEAD_LOW | EQP_HEAD_TOP | EQP_HEAD_MID
    private const int WBow = 11, WRevolver = 17, WRifle = 18, WGatling = 19, WShotgun = 20, WGrenade = 21;
    private const int ClassNormal = 0, ClassBoss = 1, RcNone = -1, ClassNone = -1;
    private const int AutospellForceAll = 0x3;

    private static bool ChkElement(int e) => e > -1 && e < BonusDims.EleMax;
    private static bool ChkRace(int r) => r > -1 && r < BonusDims.RcMax;
    private static bool ChkRace2(int r) => r > 0 && r < BonusDims.Rc2Max;
    private static bool ChkClass(int c) => c > -1 && c < BonusDims.ClassMax;
    private static bool ChkSize(int s) => s >= 0 && s < BonusDims.SzMax;

    private static short Cap16(int v) => (short)Math.Clamp(v, short.MinValue, short.MaxValue);

    /// <summary>
    /// Runs one modifier: values.Count = 1 is bonus, 2 bonus2 ... 5 bonus5 (buildin_bonus picks the function the
    /// same way from the argument count). Returns false when the type is not handled by that function.
    /// </summary>
    public static bool Apply(StatusData s, BonusState b, int weapon, int type, IReadOnlyList<int> v, string? skill = null) => v.Count switch
    {
        0 or 1 => Bonus(s, b, weapon, type, v.Count == 0 ? 0 : v[0]),
        2 => Bonus2(s, b, type, v[0], v[1], skill),
        3 => Bonus3(b, type, v[0], v[1], v[2], skill),
        4 => Bonus4(b, type, v[0], v[1], v[2], v[3], skill),
        5 => Bonus5(b, type, v[0], v[1], v[2], v[3], v[4], skill),
        _ => false,
    };

    // Ported from rathena src/map/pc.cpp:3725-4488 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus. <paramref name="weapon"/> is sd->status.weapon (W_*).</summary>
    public static bool Bonus(StatusData status, BonusState sd, int weapon, int type, int val)
    {
        var lr = sd.LrFlag;
        var notArrow = lr != LrFlag.Arrow;
        int bonus;
        switch (type)
        {
            case SpType.SP_STR: case SpType.SP_AGI: case SpType.SP_VIT: case SpType.SP_INT: case SpType.SP_DEX: case SpType.SP_LUK:
                if (notArrow) sd.ParamBonus[type - SpType.SP_STR] += val;
                break;
            case SpType.SP_POW: case SpType.SP_STA: case SpType.SP_WIS: case SpType.SP_SPL: case SpType.SP_CON: case SpType.SP_CRT:
                if (notArrow) sd.ParamBonus[type - SpType.SP_POW + ParamPow] += val;
                break;
            case SpType.SP_ATK1:
                if (lr == LrFlag.None) status.Rhw.Atk = Math.Clamp(status.Rhw.Atk + val, 0, ushort.MaxValue);
                else if (lr == LrFlag.Weapon) status.Lhw.Atk = Math.Clamp(status.Lhw.Atk + val, 0, ushort.MaxValue);
                break;
            case SpType.SP_ATK2:
                if (lr == LrFlag.None) status.Rhw.Atk2 = Math.Clamp(status.Rhw.Atk2 + val, 0, ushort.MaxValue);
                else if (lr == LrFlag.Weapon) status.Lhw.Atk2 = Math.Clamp(status.Lhw.Atk2 + val, 0, ushort.MaxValue);
                break;
            case SpType.SP_BASE_ATK:
                if (notArrow) sd.Eatk = Cap16(sd.Eatk + val); // RENEWAL
                break;
            case SpType.SP_DEF1:
                if (notArrow) status.Def = Cap16(status.Def + val); // RENEWAL: SHRT range
                break;
            case SpType.SP_DEF2:
                if (notArrow) status.Def2 = Cap16(status.Def2 + val);
                break;
            case SpType.SP_MDEF1:
                if (notArrow)
                {
                    bonus = status.Mdef + val;
                    status.Mdef = Cap16(bonus);
                    if (lr == LrFlag.Shield) sd.ShieldMdef += bonus; // Shield, used for royal guard
                }
                break;
            case SpType.SP_MDEF2:
                if (notArrow) status.Mdef2 = Cap16(status.Mdef2 + val);
                break;
            case SpType.SP_HIT:
                if (notArrow) status.Hit = Cap16(status.Hit + val);
                else sd.ArrowHit += val;
                break;
            case SpType.SP_FLEE1:
                if (notArrow) status.Flee = Cap16(status.Flee + val);
                break;
            case SpType.SP_FLEE2:
                if (notArrow) status.Flee2 = Cap16(status.Flee2 + val * 10);
                break;
            case SpType.SP_CRITICAL:
                if (notArrow) status.Cri = Cap16(status.Cri + val * 10);
                else sd.ArrowCri += val * 10;
                break;
            case SpType.SP_PATK: if (notArrow) status.Patk = Cap16(status.Patk + val); break;
            case SpType.SP_SMATK: if (notArrow) status.Smatk = Cap16(status.Smatk + val); break;
            case SpType.SP_RES: if (notArrow) status.Res = Cap16(status.Res + val); break;
            case SpType.SP_MRES: if (notArrow) status.Mres = Cap16(status.Mres + val); break;
            case SpType.SP_HPLUS: if (notArrow) status.Hplus = Cap16(status.Hplus + val); break;
            case SpType.SP_CRATE: if (notArrow) status.Crate = Cap16(status.Crate + val); break;
            case SpType.SP_ATKELE:
                if (!ChkElement(val)) return Invalid(sd, type, val);
                switch (lr)
                {
                    case LrFlag.Arrow:
                        if (weapon is WBow or WRevolver or WRifle or WGatling or WShotgun or WGrenade) status.Rhw.Ele = val; // become weapon element
                        else sd.ArrowEle = val; // become arrow element
                        break;
                    case LrFlag.Weapon: status.Lhw.Ele = val; break;
                    default: status.Rhw.Ele = val; break;
                }
                break;
            case SpType.SP_DEFELE:
                if (!ChkElement(val)) return Invalid(sd, type, val);
                if (notArrow) status.DefEle = val;
                break;
            case SpType.SP_MAXHP: if (notArrow) sd.Hp += val; break;
            case SpType.SP_MAXSP: if (notArrow) sd.Sp += val; break;
            case SpType.SP_MAXAP: if (notArrow) sd.Ap += val; break;
            case SpType.SP_MAXHPRATE: if (notArrow) sd.HpRate += val; break;
            case SpType.SP_MAXSPRATE: if (notArrow) sd.SpRate += val; break;
            case SpType.SP_MAXAPRATE: if (notArrow) sd.ApRate += val; break;
            case SpType.SP_SPRATE: if (notArrow) sd.DspRate += val; break;
            case SpType.SP_ATTACKRANGE:
                switch (lr)
                {
                    case LrFlag.Arrow:
                        if (weapon is WBow or WRevolver or WRifle or WGatling or WShotgun or WGrenade) status.Rhw.Range += val;
                        break;
                    case LrFlag.Weapon: status.Lhw.Range += val; break;
                    default: status.Rhw.Range += val; break;
                }
                break;
            case SpType.SP_SPEED_RATE: if (notArrow) sd.SpeedRate = Math.Min(sd.SpeedRate, -val); break; // non stackable increase
            case SpType.SP_SPEED_ADDRATE: if (notArrow) sd.SpeedAddRate -= val; break;
            case SpType.SP_ASPD: if (notArrow) sd.AspdAdd -= 10 * val; break; // raw increase
            case SpType.SP_ASPD_RATE: if (notArrow) sd.AspdRate2 += val; break; // RENEWAL_ASPD
            case SpType.SP_HP_RECOV_RATE: if (notArrow) sd.HpRecovRate += val; break;
            case SpType.SP_SP_RECOV_RATE: if (notArrow) sd.SpRecovRate += val; break;
            case SpType.SP_CRITICAL_DEF: if (notArrow) sd.CriticalDef += val; break;
            case SpType.SP_NEAR_ATK_DEF: if (notArrow) sd.NearAttackDefRate += val; break;
            case SpType.SP_LONG_ATK_DEF: if (notArrow) sd.LongAttackDefRate += val; break;
            case SpType.SP_DOUBLE_RATE: if (lr == LrFlag.None && sd.DoubleRate < val) sd.DoubleRate = val; break;
            case SpType.SP_DOUBLE_ADD_RATE: if (lr == LrFlag.None) sd.DoubleAddRate += val; break;
            case SpType.SP_MATK_RATE: if (notArrow) sd.MatkRate += val; break;
            case SpType.SP_IGNORE_DEF_ELE:
                if (!ChkElement(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.IgnoreDefEle |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.IgnoreDefEle |= 1 << val;
                break;
            case SpType.SP_IGNORE_DEF_RACE:
                if (!ChkRace(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.IgnoreDefRace |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.IgnoreDefRace |= 1 << val;
                break;
            case SpType.SP_IGNORE_DEF_CLASS:
                if (!ChkClass(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.IgnoreDefClass |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.IgnoreDefClass |= 1 << val;
                break;
            case SpType.SP_ATK_RATE: if (notArrow) sd.AtkRate += val; break; // RENEWAL
            case SpType.SP_MAGIC_ATK_DEF: if (notArrow) sd.MagicDefRate += val; break;
            case SpType.SP_MISC_ATK_DEF: if (notArrow) sd.MiscDefRate += val; break;
            case SpType.SP_IGNORE_MDEF_ELE:
                if (!ChkElement(val)) return Invalid(sd, type, val);
                if (notArrow) sd.IgnoreMdefEle |= 1 << val;
                break;
            case SpType.SP_IGNORE_MDEF_RACE:
                if (!ChkRace(val)) return Invalid(sd, type, val);
                if (notArrow) sd.IgnoreMdefRace |= 1 << val;
                break;
            case SpType.SP_PERFECT_HIT_RATE: if (notArrow && sd.PerfectHit < val) sd.PerfectHit = val; break;
            case SpType.SP_PERFECT_HIT_ADD_RATE: if (notArrow) sd.PerfectHitAdd += val; break;
            case SpType.SP_CRITICAL_RATE: if (notArrow) sd.CriticalRate += val; break;
            case SpType.SP_DEF_RATIO_ATK_ELE:
                if (!ChkElement(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.DefRatioAtkEle |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.DefRatioAtkEle |= 1 << val;
                break;
            case SpType.SP_DEF_RATIO_ATK_RACE:
                if (!ChkRace(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.DefRatioAtkRace |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.DefRatioAtkRace |= 1 << val;
                break;
            case SpType.SP_DEF_RATIO_ATK_CLASS:
                if (!ChkClass(val)) return Invalid(sd, type, val);
                if (lr == LrFlag.None) sd.RightWeapon.DefRatioAtkClass |= 1 << val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.DefRatioAtkClass |= 1 << val;
                break;
            case SpType.SP_HIT_RATE: if (notArrow) sd.HitRate += val; break;
            case SpType.SP_FLEE_RATE: if (notArrow) sd.FleeRate += val; break;
            case SpType.SP_FLEE2_RATE: if (notArrow) sd.Flee2Rate += val; break;
            case SpType.SP_DEF_RATE: if (notArrow) sd.DefRate += val; break;
            case SpType.SP_DEF2_RATE: if (notArrow) sd.Def2Rate += val; break;
            case SpType.SP_MDEF_RATE: if (notArrow) sd.MdefRate += val; break;
            case SpType.SP_MDEF2_RATE: if (notArrow) sd.Mdef2Rate += val; break;
            case SpType.SP_PATK_RATE: if (notArrow) sd.PatkRate += val; break;
            case SpType.SP_SMATK_RATE: if (notArrow) sd.SmatkRate += val; break;
            case SpType.SP_RES_RATE: if (notArrow) sd.ResRate += val; break;
            case SpType.SP_MRES_RATE: if (notArrow) sd.MresRate += val; break;
            case SpType.SP_HPLUS_RATE: if (notArrow) sd.HplusRate += val; break;
            case SpType.SP_CRATE_RATE: if (notArrow) sd.CrateRate += val; break;
            case SpType.SP_RESTART_FULL_RECOVER: if (notArrow) sd.RestartFullRecover = true; break;
            case SpType.SP_NO_CASTCANCEL: if (notArrow) sd.NoCastCancel = true; break;
            case SpType.SP_NO_CASTCANCEL2: if (notArrow) sd.NoCastCancel2 = true; break;
            case SpType.SP_NO_SIZEFIX: if (notArrow) sd.NoSizeFix = true; break;
            case SpType.SP_NO_MAGIC_DAMAGE: if (notArrow) sd.NoMagicDamage = Math.Clamp(val + sd.NoMagicDamage, 0, 100); break;
            case SpType.SP_NO_WEAPON_DAMAGE: if (notArrow) sd.NoWeaponDamage = Math.Clamp(val + sd.NoWeaponDamage, 0, 100); break;
            case SpType.SP_NO_MISC_DAMAGE: if (notArrow) sd.NoMiscDamage = Math.Clamp(val + sd.NoMiscDamage, 0, 100); break;
            case SpType.SP_NO_GEMSTONE: if (notArrow) sd.NoGemstone = true; break; // VIP no_gemstone == 2 not ported
            case SpType.SP_INTRAVISION: if (notArrow) sd.Intravision = true; break; // clif_status_load: StatusNotify.Recalc
            case SpType.SP_NO_KNOCKBACK: if (notArrow) sd.NoKnockback = true; break;
            case SpType.SP_SPLASH_RANGE: if (sd.SplashRange < val) sd.SplashRange = val; break;
            case SpType.SP_SPLASH_ADD_RANGE: sd.SplashAddRange += val; break;
            case SpType.SP_SHORT_WEAPON_DAMAGE_RETURN: if (notArrow) sd.ShortWeaponDamageReturn += val; break;
            case SpType.SP_LONG_WEAPON_DAMAGE_RETURN: if (notArrow) sd.LongWeaponDamageReturn += val; break;
            case SpType.SP_MAGIC_DAMAGE_RETURN: if (notArrow) sd.MagicDamageReturn += val; break;
            case SpType.SP_REDUCE_DAMAGE_RETURN: if (notArrow) sd.ReduceDamageReturn += val; break;
            case SpType.SP_ALL_STATS:
                if (notArrow) for (var i = 0; i < 6; i++) sd.ParamBonus[ParamStr + i] += val;
                break;
            case SpType.SP_ALL_TRAIT_STATS:
                if (notArrow) for (var i = 0; i < 6; i++) sd.ParamBonus[ParamPow + i] += val;
                break;
            case SpType.SP_AGI_VIT:
                if (notArrow) { sd.ParamBonus[1] += val; sd.ParamBonus[2] += val; }
                break;
            case SpType.SP_AGI_DEX_STR:
                if (notArrow) { sd.ParamBonus[1] += val; sd.ParamBonus[4] += val; sd.ParamBonus[0] += val; }
                break;
            case SpType.SP_PERFECT_HIDE: if (notArrow) sd.PerfectHiding = true; break;
            case SpType.SP_UNBREAKABLE: if (notArrow) sd.Unbreakable += val; break;
            case SpType.SP_UNBREAKABLE_WEAPON: if (notArrow) sd.UnbreakableEquip |= EqpWeapon; break;
            case SpType.SP_UNBREAKABLE_ARMOR: if (notArrow) sd.UnbreakableEquip |= EqpArmor; break;
            case SpType.SP_UNBREAKABLE_HELM: if (notArrow) sd.UnbreakableEquip |= EqpHelm; break;
            case SpType.SP_UNBREAKABLE_SHIELD: if (notArrow) sd.UnbreakableEquip |= EqpShield; break;
            case SpType.SP_UNBREAKABLE_GARMENT: if (notArrow) sd.UnbreakableEquip |= EqpGarment; break;
            case SpType.SP_UNBREAKABLE_SHOES: if (notArrow) sd.UnbreakableEquip |= EqpShoes; break;
            case SpType.SP_CLASSCHANGE: if (notArrow) sd.ClassChange = val; break;
            case SpType.SP_SKILL_RATIO: if (notArrow) sd.SkillRatio += val; break;
            case SpType.SP_SHORT_ATK_RATE: if (notArrow) sd.ShortAttackAtkRate += val; break;
            case SpType.SP_LONG_ATK_RATE: if (notArrow) sd.LongAttackAtkRate += val; break;
            case SpType.SP_NON_CRIT_ATK_RATE: if (notArrow) sd.NonCritAtkRate += val; break;
            case SpType.SP_BREAK_WEAPON_RATE: if (notArrow) sd.BreakWeaponRate += val; break;
            case SpType.SP_BREAK_ARMOR_RATE: if (notArrow) sd.BreakArmorRate += val; break;
            case SpType.SP_ADD_STEAL_RATE: if (notArrow) sd.AddStealRate += val; break;
            case SpType.SP_DELAYRATE: if (notArrow) sd.DelayRate -= val; break;
            case SpType.SP_CRIT_ATK_RATE: if (notArrow) sd.CritAtkRate += val; break;
            case SpType.SP_CRIT_DEF_RATE: if (notArrow) sd.CritDefRate += val; break;
            case SpType.SP_NO_REGEN: if (notArrow) sd.RegenBlock |= val; break;
            case SpType.SP_UNSTRIPABLE_WEAPON: if (notArrow) sd.UnstripableEquip |= EqpWeapon; break;
            case SpType.SP_UNSTRIPABLE: case SpType.SP_UNSTRIPABLE_ARMOR: if (notArrow) sd.UnstripableEquip |= EqpArmor; break;
            case SpType.SP_UNSTRIPABLE_HELM: if (notArrow) sd.UnstripableEquip |= EqpHelm; break;
            case SpType.SP_UNSTRIPABLE_SHIELD: if (notArrow) sd.UnstripableEquip |= EqpShield; break;
            case SpType.SP_HP_DRAIN_VALUE:
                if (lr == LrFlag.None) { sd.RightWeapon.HpDrainClass[ClassNormal] += val; sd.RightWeapon.HpDrainClass[ClassBoss] += val; }
                else if (lr == LrFlag.Weapon) { sd.LeftWeapon.HpDrainClass[ClassNormal] += val; sd.LeftWeapon.HpDrainClass[ClassBoss] += val; }
                break;
            case SpType.SP_SP_DRAIN_VALUE:
                if (lr == LrFlag.None) { sd.RightWeapon.SpDrainClass[ClassNormal] += val; sd.RightWeapon.SpDrainClass[ClassBoss] += val; }
                else if (lr == LrFlag.Weapon) { sd.LeftWeapon.SpDrainClass[ClassNormal] += val; sd.LeftWeapon.SpDrainClass[ClassBoss] += val; }
                break;
            case SpType.SP_SP_GAIN_VALUE: if (lr == LrFlag.None) sd.SpGainValue += val; break;
            case SpType.SP_HP_GAIN_VALUE: if (lr == LrFlag.None) sd.HpGainValue += val; break;
            case SpType.SP_LONG_SP_GAIN_VALUE: if (lr == LrFlag.None) sd.LongSpGainValue += val; break;
            case SpType.SP_LONG_HP_GAIN_VALUE: if (lr == LrFlag.None) sd.LongHpGainValue += val; break;
            case SpType.SP_MAGIC_SP_GAIN_VALUE: if (lr == LrFlag.None) sd.MagicSpGainValue += val; break;
            case SpType.SP_MAGIC_HP_GAIN_VALUE: if (lr == LrFlag.None) sd.MagicHpGainValue += val; break;
            case SpType.SP_ADD_HEAL_RATE: if (notArrow) sd.AddHealRate += val; break;
            case SpType.SP_ADD_HEAL2_RATE: if (notArrow) sd.AddHeal2Rate += val; break;
            case SpType.SP_ADD_ITEM_HEAL_RATE: if (notArrow) sd.ItemHealRate2 += val; break;
            case SpType.SP_EMATK: if (notArrow) sd.Ematk += val; break;
            case SpType.SP_EMATK_HIDDEN: if (notArrow) sd.EmatkHidden += val; break;
            case SpType.SP_ADD_VARIABLECAST: if (notArrow) sd.AddVarCast += val; break;
            // RENEWAL_CAST
            case SpType.SP_FIXCASTRATE: if (notArrow) sd.FixCastRate = Math.Min(sd.FixCastRate, val); break;
            case SpType.SP_ADD_FIXEDCAST: if (notArrow) sd.AddFixCast += val; break;
            case SpType.SP_CASTRATE: case SpType.SP_VARCASTRATE: if (notArrow) sd.VarCastRate -= val; break;
            case SpType.SP_ADDMAXWEIGHT: if (notArrow) sd.AddMaxWeight += val; break;
            case SpType.SP_ABSORB_DMG_MAXHP: sd.AbsorbDmgMaxHp = Math.Max(sd.AbsorbDmgMaxHp, val); break;
            case SpType.SP_ABSORB_DMG_MAXHP2: sd.AbsorbDmgMaxHp2 = Math.Max(sd.AbsorbDmgMaxHp2, val); break;
            case SpType.SP_CRITICAL_RANGEATK:
                if (notArrow) sd.CriticalRangeAtk += val * 10;
                else sd.ArrowCri += val * 10;
                break;
            case SpType.SP_WEAPON_ATK_RATE: if (notArrow) sd.WeaponAtkRate += val; break;
            case SpType.SP_WEAPON_MATK_RATE: if (notArrow) sd.WeaponMatkRate += val; break;
            case SpType.SP_NO_MADO_FUEL: if (notArrow) sd.NoMadoFuel = true; break;
            case SpType.SP_NO_WALK_DELAY: if (notArrow) sd.NoWalkDelay = true; break;
            case SpType.SP_ADD_ITEM_SPHEAL_RATE: if (notArrow) sd.ItemSpHealRate2 += val; break;
            default:
                sd.Unknown.Add($"bonus {type}");
                return false;
        }
        return true;
    }

    // Ported from rathena src/map/pc.cpp:4498-5154 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus2.</summary>
    public static bool Bonus2(StatusData status, BonusState sd, int type, int type2, int val, string? skill = null)
    {
        _ = status;
        var lr = sd.LrFlag;
        var notArrow = lr != LrFlag.Arrow;
        switch (type)
        {
            case SpType.SP_ADDELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (lr is LrFlag.None or LrFlag.Shield) sd.RightWeapon.AddEle[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.AddEle[type2] += val;
                else sd.ArrowAddEle[type2] += val;
                break;
            case SpType.SP_ADDRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (lr is LrFlag.None or LrFlag.Shield) sd.RightWeapon.AddRace[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.AddRace[type2] += val;
                else sd.ArrowAddRace[type2] += val;
                break;
            case SpType.SP_ADDCLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (lr is LrFlag.None or LrFlag.Shield) sd.RightWeapon.AddClass[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.AddClass[type2] += val;
                else sd.ArrowAddClass[type2] += val;
                break;
            case SpType.SP_ADDSIZE:
                if (!ChkSize(type2)) return Invalid(sd, type, type2);
                if (lr is LrFlag.None or LrFlag.Shield) sd.RightWeapon.AddSize[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.AddSize[type2] += val;
                else sd.ArrowAddSize[type2] += val;
                break;
            case SpType.SP_SUBELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SubEleScript[type2] += val;
                break;
            case SpType.SP_SUBRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SubRace[type2] += val;
                break;
            case SpType.SP_SUBCLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SubClass[type2] += val;
                break;
            case SpType.SP_ADDEFF: case SpType.SP_ADDEFF2:
                Defer(sd, 2, type, skill, type2, val); // pc_bonus_addeff needs the status-change table (M6)
                break;
            case SpType.SP_RESEFF:
                if (notArrow) ItemBonusAdd(sd.ResEff, type2, null, val, true);
                break;
            case SpType.SP_MAGIC_ADDELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAddEleScript[type2] += val;
                break;
            case SpType.SP_MAGIC_ADDRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAddRace[type2] += val;
                break;
            case SpType.SP_MAGIC_ADDCLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAddClass[type2] += val;
                break;
            case SpType.SP_MAGIC_ADDSIZE:
                if (!ChkSize(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAddSize[type2] += val;
                break;
            case SpType.SP_MAGIC_ATK_ELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAtkEle[type2] += val;
                break;
            case SpType.SP_ADD_DAMAGE_CLASS:
                ItemBonusAdd(lr != LrFlag.None ? sd.LeftWeapon.AddDmg : sd.RightWeapon.AddDmg, type2, null, val, false);
                break;
            case SpType.SP_ADD_MAGIC_DAMAGE_CLASS: if (notArrow) ItemBonusAdd(sd.AddMdmg, type2, null, val, false); break;
            case SpType.SP_ADD_DEF_MONSTER: if (notArrow) ItemBonusAdd(sd.AddDef, type2, null, val, false); break;
            case SpType.SP_ADD_MDEF_MONSTER: if (notArrow) ItemBonusAdd(sd.AddMdef, type2, null, val, false); break;
            case SpType.SP_HP_DRAIN_RATE:
                if (lr == LrFlag.None) { sd.RightWeapon.HpDrainRateRate += type2; sd.RightWeapon.HpDrainRatePer += val; }
                else if (lr == LrFlag.Weapon) { sd.LeftWeapon.HpDrainRateRate += type2; sd.LeftWeapon.HpDrainRatePer += val; }
                break;
            case SpType.SP_SP_DRAIN_RATE:
                if (lr == LrFlag.None) { sd.RightWeapon.SpDrainRateRate += type2; sd.RightWeapon.SpDrainRatePer += val; }
                else if (lr == LrFlag.Weapon) { sd.LeftWeapon.SpDrainRateRate += type2; sd.LeftWeapon.SpDrainRatePer += val; }
                break;
            case SpType.SP_SP_VANISH_RATE: if (notArrow) AddVanish(sd.SpVanish, type2, val, BonusDims.BfNormal); break;
            case SpType.SP_HP_VANISH_RATE: if (notArrow) AddVanish(sd.HpVanish, type2, val, BonusDims.BfNormal); break;
            case SpType.SP_GET_ZENY_NUM:
                if (notArrow && sd.GetZenyRate < val) { sd.GetZenyRate = val; sd.GetZenyNum = type2; }
                break;
            case SpType.SP_ADD_GET_ZENY_NUM:
                if (notArrow) { sd.GetZenyRate += val; sd.GetZenyNum += type2; }
                break;
            case SpType.SP_WEAPON_COMA_ELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) { sd.WeaponComaEle[type2] += val; sd.BonusComa = true; }
                break;
            case SpType.SP_WEAPON_COMA_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) { sd.WeaponComaRace[type2] += val; sd.BonusComa = true; }
                break;
            case SpType.SP_WEAPON_COMA_CLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) { sd.WeaponComaClass[type2] += val; sd.BonusComa = true; }
                break;
            case SpType.SP_WEAPON_ATK:
                if (notArrow && type2 >= 0 && type2 < sd.WeaponAtk.Length) sd.WeaponAtk[type2] += val;
                break;
            case SpType.SP_WEAPON_DAMAGE_RATE:
                if (notArrow && type2 >= 0 && type2 < sd.WeaponDamageRate.Length) sd.WeaponDamageRate[type2] += val;
                break;
            case SpType.SP_CRITICAL_ADDRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.CritAddRace[type2] += val * 10;
                break;
            case SpType.SP_ADDEFF_WHENHIT:
                Defer(sd, 2, type, skill, type2, val); // pc_bonus_addeff (M6)
                break;
            case SpType.SP_SKILL_ATK: if (notArrow) ItemBonusAdd(sd.SkillAtk, type2, skill, val, false); break;
            case SpType.SP_SKILL_HEAL: if (notArrow) ItemBonusAdd(sd.SkillHeal, type2, skill, val, false); break;
            case SpType.SP_SKILL_HEAL2: if (notArrow) ItemBonusAdd(sd.SkillHeal2, type2, skill, val, false); break;
            case SpType.SP_ADD_SKILL_BLOW: if (notArrow) ItemBonusAdd(sd.SkillBlown, type2, skill, val, false); break;
            case SpType.SP_HP_LOSS_RATE: if (notArrow) AddRegen(sd.HpLoss, type2, val); break;
            case SpType.SP_HP_REGEN_RATE: if (notArrow) AddRegen(sd.HpRegen, type2, val); break;
            case SpType.SP_REGEN_PERCENT_HP: if (notArrow) AddRegen(sd.PercentHpRegen, type2, val); break;
            case SpType.SP_REGEN_PERCENT_SP: if (notArrow) AddRegen(sd.PercentSpRegen, type2, val); break;
            case SpType.SP_ADDRACE2:
                if (!ChkRace2(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.RightWeapon.AddRace2[type2] += val;
                else sd.LeftWeapon.AddRace2[type2] += val;
                break;
            case SpType.SP_SUBSIZE:
                if (!ChkSize(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SubSize[type2] += val;
                break;
            case SpType.SP_WEAPON_SUBSIZE:
                if (!ChkSize(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.WeaponSubSize[type2] += val;
                break;
            case SpType.SP_MAGIC_SUBSIZE:
                if (!ChkSize(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicSubSize[type2] += val;
                break;
            case SpType.SP_SUBRACE2:
                if (!ChkRace2(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SubRace2[type2] += val;
                break;
            case SpType.SP_ADD_ITEM_HEAL_RATE: if (notArrow) ItemBonusAdd(sd.ItemHealRate, type2, null, val, false); break; // item_db.exists not checked
            case SpType.SP_ADD_ITEMGROUP_HEAL_RATE: if (notArrow) ItemBonusAdd(sd.ItemGroupHealRate, type2, null, val, false); break;
            case SpType.SP_EXP_ADDRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.ExpAddRace[type2] += val;
                break;
            case SpType.SP_EXP_ADDCLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.ExpAddClass[type2] += val;
                break;
            case SpType.SP_SP_GAIN_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SpGainRace[type2] += val;
                break;
            case SpType.SP_ADD_MONSTER_DROP_ITEM: if (notArrow) sd.AddDrops.Add(new AddDrop(type2, 0, BonusDims.ClassAll, RcNone, val)); break;
            case SpType.SP_ADD_MONSTER_DROP_ITEMGROUP: if (notArrow) sd.AddDrops.Add(new AddDrop(0, type2, BonusDims.ClassAll, RcNone, val)); break;
            case SpType.SP_SP_LOSS_RATE: if (notArrow) AddRegen(sd.SpLoss, type2, val); break;
            case SpType.SP_SP_REGEN_RATE: if (notArrow) AddRegen(sd.SpRegen, type2, val); break;
            case SpType.SP_HP_DRAIN_VALUE_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (lr == LrFlag.None) sd.RightWeapon.HpDrainRace[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.HpDrainRace[type2] += val;
                break;
            case SpType.SP_SP_DRAIN_VALUE_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (lr == LrFlag.None) sd.RightWeapon.SpDrainRace[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.SpDrainRace[type2] += val;
                break;
            case SpType.SP_HP_DRAIN_VALUE_CLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (lr == LrFlag.None) sd.RightWeapon.HpDrainClass[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.HpDrainClass[type2] += val;
                break;
            case SpType.SP_SP_DRAIN_VALUE_CLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (lr == LrFlag.None) sd.RightWeapon.SpDrainClass[type2] += val;
                else if (lr == LrFlag.Weapon) sd.LeftWeapon.SpDrainClass[type2] += val;
                break;
            case SpType.SP_IGNORE_MDEF_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreMdefByRace[type2] += val;
                break;
            case SpType.SP_IGNORE_MDEF_CLASS_RATE:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreMdefByClass[type2] += val;
                break;
            case SpType.SP_IGNORE_DEF_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreDefByRace[type2] += val;
                break;
            case SpType.SP_SP_IGNORE_RES_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreResByRace[type2] += val;
                break;
            case SpType.SP_SP_IGNORE_MRES_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreMresByRace[type2] += val;
                break;
            case SpType.SP_IGNORE_DEF_CLASS_RATE:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreDefByClass[type2] += val;
                break;
            case SpType.SP_SKILL_USE_SP_RATE: if (notArrow) ItemBonusAdd(sd.SkillUseSpRate, type2, skill, val, true); break;
            case SpType.SP_SKILL_DELAY: if (notArrow) ItemBonusAdd(sd.SkillDelay, type2, skill, val, false); break;
            case SpType.SP_SKILL_COOLDOWN: if (notArrow) ItemBonusAdd(sd.SkillCooldown, type2, skill, val, false); break;
            case SpType.SP_SKILL_VARIABLECAST: if (notArrow) ItemBonusAdd(sd.SkillVarCast, type2, skill, val, false); break;
            case SpType.SP_SKILL_FIXEDCAST: if (notArrow) ItemBonusAdd(sd.SkillFixCast, type2, skill, val, false); break;
            // RENEWAL_CAST
            case SpType.SP_CASTRATE: case SpType.SP_VARCASTRATE: if (notArrow) ItemBonusAdd(sd.SkillCastRate, type2, skill, -val, true); break; // inversed value
            case SpType.SP_FIXCASTRATE: if (notArrow) ItemBonusAdd(sd.SkillFixCastRate, type2, skill, -val, true); break;
            case SpType.SP_SKILL_USE_SP: if (notArrow) ItemBonusAdd(sd.SkillUseSp, type2, skill, val, false); break;
            case SpType.SP_SUB_SKILL: ItemBonusAdd(sd.SubSkill, type2, skill, val, false); break;
            case SpType.SP_SUBDEF_ELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                sd.SubDefEle[type2] += val;
                break;
            case SpType.SP_COMA_CLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                sd.ComaClass[type2] += val;
                sd.BonusComa = true;
                break;
            case SpType.SP_COMA_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                sd.ComaRace[type2] += val;
                sd.BonusComa = true;
                break;
            case SpType.SP_MAGIC_ADDRACE2:
                if (!ChkRace2(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MagicAddRace2[type2] += val;
                break;
            case SpType.SP_IGNORE_MDEF_RACE2_RATE:
                if (!ChkRace2(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.IgnoreMdefByRace2[type2] += val;
                break;
            case SpType.SP_DROP_ADDRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.DropAddRace[type2] += val;
                break;
            case SpType.SP_DROP_ADDCLASS:
                if (!ChkClass(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.DropAddClass[type2] += val;
                break;
            case SpType.SP_MAGIC_SUBDEF_ELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                sd.MagicSubDefEle[type2] += val;
                break;
            case SpType.SP_ADD_ITEM_SPHEAL_RATE: if (notArrow) ItemBonusAdd(sd.ItemSpHealRate, type2, null, val, false); break;
            case SpType.SP_ADD_ITEMGROUP_SPHEAL_RATE: if (notArrow) ItemBonusAdd(sd.ItemGroupSpHealRate, type2, null, val, false); break;
            default:
                sd.Unknown.Add($"bonus2 {type}");
                return false;
        }
        return true;
    }

    // Ported from rathena src/map/pc.cpp:5164-5296 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus3.</summary>
    public static bool Bonus3(BonusState sd, int type, int type2, int type3, int val, string? skill = null)
    {
        var notArrow = sd.LrFlag != LrFlag.Arrow;
        switch (type)
        {
            case SpType.SP_ADD_MONSTER_DROP_ITEM: if (notArrow) sd.AddDrops.Add(new AddDrop(type2, 0, ClassNone, type3, val)); break;
            case SpType.SP_ADD_MONSTER_ID_DROP_ITEM: if (notArrow) sd.AddDrops.Add(new AddDrop(type2, 0, ClassNone, -type3, val)); break;
            case SpType.SP_ADD_CLASS_DROP_ITEM: if (notArrow) sd.AddDrops.Add(new AddDrop(type2, 0, type3, RcNone, val)); break;
            case SpType.SP_ADD_MONSTER_DROP_ITEMGROUP: if (notArrow) sd.AddDrops.Add(new AddDrop(0, type2, ClassNone, type3, val)); break;
            case SpType.SP_ADD_CLASS_DROP_ITEMGROUP: if (notArrow) sd.AddDrops.Add(new AddDrop(0, type2, type3, RcNone, val)); break;
            case SpType.SP_AUTOSPELL: case SpType.SP_AUTOSPELL_WHENHIT: case SpType.SP_ADDEFF: case SpType.SP_ADDEFF_WHENHIT: case SpType.SP_ADDEFF_ONSKILL:
                Defer(sd, 3, type, skill, type2, type3, val); // pc_bonus_autospell / pc_bonus_addeff (M6)
                break;
            case SpType.SP_ADDELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) AddFlagged(sd.LrFlag != LrFlag.None ? sd.LeftWeapon.AddEle2 : sd.RightWeapon.AddEle2, type2, type3, val);
                break;
            case SpType.SP_SUBELE:
                if (!ChkElement(type2)) return Invalid(sd, type, type2);
                if (notArrow) AddFlagged(sd.SubEle2, type2, type3, val);
                break;
            case SpType.SP_SUBRACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) AddFlagged(sd.SubRace3, type2, type3, val);
                break;
            case SpType.SP_SP_VANISH_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.SpVanishRace[type2] = (sd.SpVanishRace[type2].Rate + type3, sd.SpVanishRace[type2].Per + val);
                break;
            case SpType.SP_HP_VANISH_RACE_RATE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.HpVanishRace[type2] = (sd.HpVanishRace[type2].Rate + type3, sd.HpVanishRace[type2].Per + val);
                break;
            case SpType.SP_SP_VANISH_RATE: if (notArrow) AddVanish(sd.SpVanish, type2, type3, val); break;
            case SpType.SP_HP_VANISH_RATE: if (notArrow) AddVanish(sd.HpVanish, type2, type3, val); break;
            case SpType.SP_STATE_NORECOVER_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.NoRecoverStateRace[type2] = (sd.NoRecoverStateRace[type2].Value, type3, val);
                break;
            default:
                sd.Unknown.Add($"bonus3 {type}");
                return false;
        }
        return true;
    }

    // Ported from rathena src/map/pc.cpp:5305-5378 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus4.</summary>
    public static bool Bonus4(BonusState sd, int type, int type2, int type3, int type4, int val, string? skill = null)
    {
        var notArrow = sd.LrFlag != LrFlag.Arrow;
        switch (type)
        {
            case SpType.SP_AUTOSPELL: case SpType.SP_AUTOSPELL_WHENHIT: case SpType.SP_AUTOSPELL_ONSKILL:
            case SpType.SP_ADDEFF: case SpType.SP_ADDEFF_WHENHIT: case SpType.SP_ADDEFF_ONSKILL:
                Defer(sd, 4, type, skill, type2, type3, type4, type == SpType.SP_AUTOSPELL || type == SpType.SP_AUTOSPELL_WHENHIT ? val & AutospellForceAll : val);
                break;
            case SpType.SP_SET_DEF_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.DefSetRace[type2] = (val, type3, type4);
                break;
            case SpType.SP_SET_MDEF_RACE:
                if (!ChkRace(type2)) return Invalid(sd, type, type2);
                if (notArrow) sd.MdefSetRace[type2] = (val, type3, type4);
                break;
            default:
                sd.Unknown.Add($"bonus4 {type}");
                return false;
        }
        return true;
    }

    // Ported from rathena src/map/pc.cpp:5388-5428 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus5.</summary>
    public static bool Bonus5(BonusState sd, int type, int type2, int type3, int type4, int type5, int val, string? skill = null)
    {
        switch (type)
        {
            case SpType.SP_AUTOSPELL: case SpType.SP_AUTOSPELL_WHENHIT: case SpType.SP_AUTOSPELL_ONSKILL: case SpType.SP_ADDEFF_ONSKILL:
                Defer(sd, 5, type, skill, type2, type3, type4, type5, type == SpType.SP_ADDEFF_ONSKILL ? val : val & AutospellForceAll);
                break;
            default:
                sd.Unknown.Add($"bonus5 {type}");
                return false;
        }
        return true;
    }

    /// <summary>The bonus types each function handles (for the coverage report).</summary>
    public static IReadOnlySet<int> Handled(int arity)
    {
        var s = new StatusData();
        var set = new HashSet<int>();
        foreach (var f in typeof(SpType).GetFields())
        {
            var type = (int)f.GetRawConstantValue()!;
            var b = new BonusState();
            var ok = arity switch
            {
                1 => Bonus(s, b, 0, type, 1),
                2 => Bonus2(s, b, type, 1, 1),
                3 => Bonus3(b, type, 1, 1, 1),
                4 => Bonus4(b, type, 1, 1, 1, 1),
                _ => Bonus5(b, type, 1, 1, 1, 1, 1),
            };
            if (ok) set.Add(type);
        }
        return set;
    }

    /// <summary>PC_BONUS_SHOW_ERROR: a known bonus with an invalid argument; handled (true), nothing changes.</summary>
    private static bool Invalid(BonusState sd, int type, int val)
    {
        sd.Unknown.Add($"invalid argument {val} for bonus type {type}");
        return true;
    }

    private static void Defer(BonusState sd, int arity, int type, string? skill, params int[] values) =>
        sd.Deferred.Add(new DeferredBonus(arity, type, values, skill, sd.LrFlag, sd.CurrentCardId));

    // Ported from rathena src/map/pc.cpp:3657-3677 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus_itembonus; a skill given by name is keyed by the name.</summary>
    private static void ItemBonusAdd(List<ItemBonus> list, int id, string? name, int val, bool capRate)
    {
        foreach (var it in list)
        {
            if (it.Id == id && it.Name == name)
            {
                it.Val = capRate ? Math.Min(it.Val + val, 10000) : it.Val + val; // util::safe_addition_cap
                return;
            }
        }
        list.Add(new ItemBonus { Id = id, Name = name, Val = capRate ? Math.Clamp(val, -10000, 10000) : val });
    }

    // Ported from rathena src/map/pc.cpp:3554-3566 (commit 1c33058), GPL-3.0
    private static void AddRegen(List<RegenBonus> list, int value, int rate)
    {
        if (rate < 1) return;
        list.Add(new RegenBonus(value, rate));
    }

    private static int CompleteFlag(int flag)
    {
        if ((flag & BonusDims.BfRangeMask) == 0) flag |= BonusDims.BfShort | BonusDims.BfLong;
        if ((flag & BonusDims.BfWeaponMask) == 0) flag |= BonusDims.BfWeapon;
        if ((flag & BonusDims.BfSkillMask) == 0)
        {
            if ((flag & (BonusDims.BfMagic | BonusDims.BfMisc)) != 0) flag |= BonusDims.BfSkill;
            if ((flag & BonusDims.BfWeapon) != 0) flag |= BonusDims.BfNormal | BonusDims.BfSkill;
        }
        return flag;
    }

    // Ported from rathena src/map/pc.cpp:3516-3552, 3574-3650 (commit 1c33058), GPL-3.0
    /// <summary>pc_bonus_addele / pc_bonus_subele / pc_bonus_subrace: merge with an entry of the same key and flag.</summary>
    private static void AddFlagged(List<FlaggedRate> list, int key, int rate, int flag)
    {
        flag = CompleteFlag(flag);
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Key == key && list[i].Flag == flag)
            {
                list[i] = list[i] with { Rate = Math.Min(list[i].Rate + rate, 10000) };
                return;
            }
        }
        list.Add(new FlaggedRate(key, Math.Clamp(rate, -10000, 10000), flag));
    }

    // Ported from rathena src/map/pc.cpp:3684-3718 (commit 1c33058), GPL-3.0
    private static void AddVanish(List<VanishBonus> list, int rate, int per, int flag)
    {
        flag = CompleteFlag(flag);
        foreach (var it in list)
        {
            if (it.Flag == flag)
            {
                it.Rate = Math.Min(it.Rate + rate, 10000);
                it.Per += per;
                return;
            }
        }
        list.Add(new VanishBonus { Rate = Math.Clamp(rate, -10000, 10000), Per = per, Flag = flag });
    }
}
