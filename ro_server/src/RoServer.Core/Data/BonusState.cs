// The bonus fields item scripts fill (rathena map_session_data's bonus storage) and the tables they are sized by.
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.hpp: struct weapon_data 256-287, s_indexed_bonus 561-604, the vectors 606-618,
//     the race tables 621-630, struct s_bonus 632-679, the rate fields 681-685, e_lr_flag 124-129;
//   src/map/map.hpp: e_element, e_race, e_race2 (RC2_MAX); src/map/mob.hpp: e_size (SZ_MAX), e_aegis_monsterclass (CLASS_MAX).
// Moved out of Status/BonusPort.cs (Wave 4) so Data, whose MobData.Status is a StatusData carrying a BonusState, does not
// depend on Status. Status/BonusPort.cs fills these fields (pc_bonus .. pc_bonus5); tools/gate/bonus_coverage.py reads
// the declarations here and the cases there.
namespace RoServer.Core.Data;

/// <summary>pc.hpp e_lr_flag: which part of the equipment a script is running for.</summary>
public enum LrFlag : byte { None = 0, Weapon = 1, Arrow = 2, Shield = 3 }

/// <summary>Array sizes of the bonus tables (map.hpp, mob.hpp).</summary>
public static class BonusDims
{
    public const int EleAll = 10, EleMax = 11;       // e_element
    public const int RcAll = 12, RcMax = 13;         // e_race
    public const int Rc2Max = 43;                    // e_race2
    public const int ClassAll = 6, ClassMax = 7;     // e_aegis_monsterclass (CLASS_BATTLEFIELD = 4, CLASS_EVENT = 5)
    public const int SzAll = 3, SzMax = 4;           // e_size
    public const int ParamMax = 12;                  // PARAM_STR .. PARAM_CRT
    // battle.hpp e_battle_flag
    public const int BfWeapon = 0x1, BfMagic = 0x2, BfMisc = 0x4, BfShort = 0x10, BfLong = 0x40, BfSkill = 0x100, BfNormal = 0x200;
    public const int BfWeaponMask = BfWeapon | BfMagic | BfMisc, BfRangeMask = BfShort | BfLong, BfSkillMask = BfSkill | BfNormal;
}

/// <summary>struct s_item_bonus (an id keyed bonus); Name keeps a skill name the server cannot resolve yet.</summary>
public sealed class ItemBonus
{
    public int Id;
    public string? Name;
    public int Val;
}

/// <summary>struct s_addele2 / s_addrace2: element or race bonus limited to some attack kinds.</summary>
public readonly record struct FlaggedRate(int Key, int Rate, int Flag);

/// <summary>struct s_regen; Tick is the time accumulated since the last tick (pc_bleeding, pc_regen).</summary>
public sealed record RegenBonus(int Value, int Rate)
{
    public long Tick;
}

/// <summary>struct s_vanish_bonus.</summary>
public sealed class VanishBonus { public int Rate, Per, Flag; }

/// <summary>struct s_add_drop.</summary>
public readonly record struct AddDrop(int NameId, int Group, int Class, int Race, int Rate);

/// <summary>A bonus kept as given for a system that does not exist yet (autospell, addeff).</summary>
/// <summary>A bonus kept for ItemAutoEffects; CardId is current_equip_card_id (0 for the item's own script).</summary>
public readonly record struct DeferredBonus(int Arity, int Type, int[] Values, string? Skill, LrFlag LrFlag, int CardId = 0);

/// <summary>struct weapon_data without atkmods/overrefine/star (those live in WeaponStatus).</summary>
public sealed class WeaponBonus
{
    public int IgnoreDefEle, IgnoreDefRace, IgnoreDefClass;
    public int DefRatioAtkEle, DefRatioAtkRace, DefRatioAtkClass;
    public readonly int[] AddEle = new int[BonusDims.EleMax];
    public readonly int[] AddRace = new int[BonusDims.RcMax];
    public readonly int[] AddClass = new int[BonusDims.ClassMax];
    public readonly int[] AddRace2 = new int[BonusDims.Rc2Max];
    public readonly int[] AddSize = new int[BonusDims.SzMax];
    public readonly int[] HpDrainRace = new int[BonusDims.RcMax];
    public readonly int[] SpDrainRace = new int[BonusDims.RcMax];
    public readonly int[] HpDrainClass = new int[BonusDims.ClassMax];
    public readonly int[] SpDrainClass = new int[BonusDims.ClassMax];
    public int HpDrainRateRate, HpDrainRatePer, SpDrainRateRate, SpDrainRatePer;
    public readonly List<ItemBonus> AddDmg = [];
    public readonly List<FlaggedRate> AddEle2 = [];
}

/// <summary>
/// The map_session_data bonus fields status_calc_pc_sub zeroes and the item scripts fill
/// (indexed_bonus, bonus, the *_rate fields, right_weapon/left_weapon, the bonus vectors).
/// </summary>
public sealed class BonusState
{
    /// <summary>sd->state.lr_flag while a script runs.</summary>
    public LrFlag LrFlag;
    /// <summary>Item id of the equipment, card or ammo whose script is running (warnings).</summary>
    public int CurrentItem;
    /// <summary>current_equip_card_id: the card whose script runs (0 for an item's own script).</summary>
    public int CurrentCardId;
    /// <summary>The equip bits of the item at current_equip_item_index (0 when there is none); buildin_autobonus reads it.</summary>
    public uint CurrentEquipPos;
    /// <summary>Unknown bonuses seen in this calculation ("bonus2 1234"), for the log and the coverage report.</summary>
    public readonly List<string> Unknown = [];

    public readonly WeaponBonus RightWeapon = new(), LeftWeapon = new();
    /// <summary>sd->bonus.setitem_hash / setitem_hash2: the card slots isequipped already matched (script.cpp:16777-16852).</summary>
    public uint SetItemHash, SetItemHash2;

    // ---- s_indexed_bonus ----
    public readonly int[] ParamBonus = new int[BonusDims.ParamMax], ParamEquip = new int[BonusDims.ParamMax];
    public readonly int[] SubEle = new int[BonusDims.EleMax], SubEleScript = new int[BonusDims.EleMax], SubDefEle = new int[BonusDims.EleMax];
    public readonly int[] SubRace = new int[BonusDims.RcMax], SubClass = new int[BonusDims.ClassMax], SubRace2 = new int[BonusDims.Rc2Max], SubSize = new int[BonusDims.SzMax];
    public readonly int[] ComaClass = new int[BonusDims.ClassMax], ComaRace = new int[BonusDims.RcMax];
    public readonly int[] WeaponComaEle = new int[BonusDims.EleMax], WeaponComaRace = new int[BonusDims.RcMax], WeaponComaClass = new int[BonusDims.ClassMax];
    public readonly int[] WeaponAtk = new int[16], WeaponDamageRate = new int[16];
    public readonly int[] ArrowAddEle = new int[BonusDims.EleMax], ArrowAddRace = new int[BonusDims.RcMax], ArrowAddClass = new int[BonusDims.ClassMax], ArrowAddSize = new int[BonusDims.SzMax];
    public readonly int[] MagicAddEle = new int[BonusDims.EleMax], MagicAddEleScript = new int[BonusDims.EleMax], MagicAddRace = new int[BonusDims.RcMax];
    public readonly int[] MagicAddClass = new int[BonusDims.ClassMax], MagicAddSize = new int[BonusDims.SzMax], MagicAtkEle = new int[BonusDims.EleMax];
    public readonly int[] WeaponSubSize = new int[BonusDims.SzMax], MagicSubSize = new int[BonusDims.SzMax];
    public readonly int[] CritAddRace = new int[BonusDims.RcMax], ExpAddRace = new int[BonusDims.RcMax], ExpAddClass = new int[BonusDims.ClassMax];
    public readonly int[] IgnoreMdefByRace = new int[BonusDims.RcMax], IgnoreMdefByClass = new int[BonusDims.ClassMax];
    public readonly int[] IgnoreDefByRace = new int[BonusDims.RcMax], IgnoreDefByClass = new int[BonusDims.ClassMax];
    public readonly int[] SpGainRace = new int[BonusDims.RcMax], MagicAddRace2 = new int[BonusDims.Rc2Max], IgnoreMdefByRace2 = new int[BonusDims.Rc2Max];
    public readonly int[] DropAddRace = new int[BonusDims.RcMax], DropAddClass = new int[BonusDims.ClassMax], MagicSubDefEle = new int[BonusDims.EleMax];
    public readonly int[] IgnoreResByRace = new int[BonusDims.RcMax], IgnoreMresByRace = new int[BonusDims.RcMax];

    // ---- vectors ----
    public readonly List<ItemBonus> SkillAtk = [], SkillUseSpRate = [], SkillUseSp = [], SkillHeal = [], SkillHeal2 = [], SkillBlown = [], SkillCastRate = [],
        SkillFixCastRate = [], SubSkill = [], SkillCooldown = [], SkillFixCast = [], SkillVarCast = [], SkillDelay = [], ItemHealRate = [], AddDef = [],
        AddMdef = [], AddMdmg = [], ResEff = [], ItemGroupHealRate = [], ItemSpHealRate = [], ItemGroupSpHealRate = [];
    public readonly List<AddDrop> AddDrops = [];
    public readonly List<FlaggedRate> SubEle2 = [], SubRace3 = [];
    public readonly List<VanishBonus> SpVanish = [], HpVanish = [];
    public readonly List<RegenBonus> HpLoss = [], SpLoss = [], HpRegen = [], SpRegen = [], PercentHpRegen = [], PercentSpRegen = [];
    /// <summary>autospell, autospell2/3, addeff, addeff_atked, addeff_onskill as given (M6).</summary>
    public readonly List<DeferredBonus> Deferred = [];

    // ---- race tables (def_set_race, mdef_set_race, norecover_state_race, hp/sp_vanish_race) ----
    public readonly (int Value, int Rate, int Tick)[] DefSetRace = new (int, int, int)[BonusDims.RcMax], MdefSetRace = new (int, int, int)[BonusDims.RcMax], NoRecoverStateRace = new (int, int, int)[BonusDims.RcMax];
    public readonly (int Rate, int Per)[] HpVanishRace = new (int, int)[BonusDims.RcMax], SpVanishRace = new (int, int)[BonusDims.RcMax];

    // ---- struct s_bonus ----
    public int Hp, Sp, Ap, AtkRate, ArrowEle, ArrowCri, ArrowHit, CriticalDef, DoubleRate;
    public int ShortAttackAtkRate, LongAttackAtkRate, NearAttackDefRate, LongAttackDefRate, MagicDefRate, MiscDefRate;
    public int IgnoreMdefEle, IgnoreMdefRace, PerfectHit, PerfectHitAdd, GetZenyRate, GetZenyNum, DoubleAddRate;
    public int ShortWeaponDamageReturn, LongWeaponDamageReturn, ReduceDamageReturn, MagicDamageReturn, BreakWeaponRate, BreakArmorRate;
    public int CritAtkRate, NonCritAtkRate, CritDefRate, ClassChange, SpeedRate, SpeedAddRate, AspdAdd, ItemHealRate2, ItemSpHealRate2, ShieldMdef;
    public int SplashRange, SplashAddRange, AddStealRate, AddHealRate, AddHeal2Rate;
    public int SpGainValue, HpGainValue, MagicSpGainValue, MagicHpGainValue, LongSpGainValue, LongHpGainValue;
    public int Unbreakable, UnbreakableEquip, UnstripableEquip, FixCastRate, VarCastRate, DelayRate, AddFixCast, AddVarCast;
    public int Ematk, EmatkHidden, Eatk, AbsorbDmgMaxHp, AbsorbDmgMaxHp2, CriticalRangeAtk, WeaponAtkRate, WeaponMatkRate, SkillRatio;

    // ---- the *_rate fields (not zeroed: status_calc_pc_sub sets them to 100) ----
    public int CastRate = 100, HpRate = 100, SpRate = 100, ApRate = 100, DspRate = 100, HpRecovRate = 100, SpRecovRate = 100, MatkRate = 100;
    public int CriticalRate = 100, HitRate = 100, FleeRate = 100, Flee2Rate = 100, DefRate = 100, Def2Rate = 100, MdefRate = 100, Mdef2Rate = 100;
    public int PatkRate = 100, SmatkRate = 100, ResRate = 100, MresRate = 100, HplusRate = 100, CrateRate = 100;
    public int AddMaxWeight;
    /// <summary>sd->regen.state.block (bNoRegen).</summary>
    public int RegenBlock;
    /// <summary>status->aspd_rate2 (RENEWAL_ASPD, bAspdRate).</summary>
    public int AspdRate2;

    // ---- special_state ----
    public bool RestartFullRecover, NoCastCancel, NoCastCancel2, NoSizeFix, NoGemstone, Intravision, NoKnockback, PerfectHiding, BonusComa, NoMadoFuel, NoWalkDelay;
    public int NoMagicDamage, NoWeaponDamage, NoMiscDamage;
}
