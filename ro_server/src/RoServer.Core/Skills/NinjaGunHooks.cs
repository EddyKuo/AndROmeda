// The Gunslinger / Rebellion and Ninja / Kagerou / Oboro hooks: the shared battle, status, skill unit and timer code calls
// these with one line each, so these jobs stay in their own files (GunslingerSkills.cs, RebellionSkills.cs, NinjaSkills.cs,
// KagerouOboroSkills.cs). Ported from rathena (commit 1c33058), GPL-3.0; each job file names its lines.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class NinjaGunHooks
{
    public static void Register(Action<SkillImpl> add)
    {
        GunslingerSkills.Register(add); // GS_*
        NinjaSkills.Register(add); // NJ_*
        KagerouOboroSkills.Register(add); // KO_*, KG_*, OB_*
        // RL_* are registered by RebellionSkills.Register (called from ThirdJobHooks2)
    }

    // ---- status_change_start / end / timer (ThirdJobHooks.cs) ----

    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type) =>
        GunslingerSkills.Check(map, bl, type) ?? RebellionSkills.Check(src, bl, type);

    public static void Start(MapInstance map, Unit? src, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        GunslingerSkills.StartValues(bl, type, val1, ref val2, ref val3, ref val4);
        NinjaSkills.StartValues(bl, type, val1, ref val2, ref val3);
        KagerouOboroSkills.StartValues(map, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        RebellionSkills.StartValues(src, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        RebellionSkills.Ended(map, bl, e);
        KagerouOboroSkills.Ended(map, bl, e);
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e) =>
        KagerouOboroSkills.Tick(map, bl, e) ?? RebellionSkills.Tick(map, bl, e);

    // ---- status calc (StatusChangeCalc.cs) ----

    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        GunslingerSkills.Stats(sc, s);
        NinjaSkills.Stats(sc, s);
        KagerouOboroSkills.Stats(sc, s);
    }

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        GunslingerSkills.Derived(sc, s);
        RebellionSkills.Derived(sc, s);
    }

    public static int Batk(StatusChanges sc) => sc.Empty ? 0 : GunslingerSkills.Batk(sc) + KagerouOboroSkills.Batk(sc);

    public static int Watk(StatusChanges sc) => sc.Empty ? 0 : RebellionSkills.Watk(sc);

    public static int Matk(StatusChanges sc) => sc.Empty ? 0 : KagerouOboroSkills.Matk(sc);

    public static int Slow(StatusChanges sc) => sc.Empty ? 0
        : Math.Max(GunslingerSkills.Slow(sc), Math.Max(NinjaSkills.Slow(sc), RebellionSkills.Slow(sc)));

    public static int AspdFixed(StatusChanges sc, int bonus) => sc.Empty ? bonus : GunslingerSkills.AspdFixed(sc, bonus);

    public static int AspdBonus(StatusChanges sc) => sc.Empty ? 0 : GunslingerSkills.AspdBonus(sc);

    /// <summary>status_calc_fix_aspd: SC_HEAT_BARREL (status.cpp:8389-8390), subtracted from the amotion.</summary>
    public static int FixAspd(StatusChanges sc) => sc.Empty ? 0 : RebellionSkills.FixAspd(sc);

    /// <summary>skill_vfcastfix's fixcast_r: SC_HEAT_BARREL (skill.cpp:10349-10350).</summary>
    public static int FixcastRate(StatusChanges sc) => sc.Empty ? 0 : RebellionSkills.FixcastRate(sc);

    // ---- skill use (status_check_skilluse) ----

    /// <summary>The cast-start blocks: SC_KAGEHUMI (status.cpp:2185).</summary>
    public static bool BlocksSkill(Unit src, Data.SkillData s) => KagerouOboroSkills.KagehumiBlocks(src, s);

    /// <summary>The checks after the cast time (flag 1): SC_KYOMU (status.cpp:2097-2105). True = the skill failed.</summary>
    public static bool FailsAfterCast(MapInstance map, Unit src, int skillId) => KagerouOboroSkills.KyomuFails(map, src, skillId);

    /// <summary>A target under SC_KYOMU reflects nothing (battle.cpp:5353, 6810).</summary>
    public static bool NoReflect(Unit target) => KagerouOboroSkills.NoReflect(target);

    /// <summary>The heals SC_AKAITSUKI turns into damage.</summary>
    public static int HealOrDamage(Unit target, int heal) => KagerouOboroSkills.Akaitsuki(target, heal);

    // ---- battle ----

    /// <summary>battle_get_weapon_element: Howling Mine under Flicker, ten charms endow a weapon-element attack.</summary>
    public static int? WeaponElement(Unit? src, Data.SkillData? sk, int lv)
    {
        if (sk is not null && RebellionSkills.Element(sk.Id) is { } e) return e;
        if (sk is null || sk.GetElement(lv) == -1) return SpiritCharms.Endow(src);
        return null;
    }

    /// <summary>battle_get_magic_element: Kaihou takes the charms' element; ten charms endow weapon-element spells.</summary>
    public static int MagicElement(Unit? src, int skillId, Data.SkillData? sk, int lv, int ele)
    {
        if (skillId == KagerouOboroSkills.KO_KAIHOU && SpiritCharms.Type(src) is var t and not SpiritCharms.TypeNone) return t;
        if (sk is not null && sk.GetElement(lv) == -1 && SpiritCharms.Endow(src) is { } endow) return endow;
        return ele;
    }

    /// <summary>battle_calc_multi_attack for a normal attack: SC_KAGEMUSYA, GS_CHAINACTION / SC_E_CHAIN. The new div, or 0.</summary>
    public static int MultiAttack(Unit? src, Unit? target, IBattleRandom rnd)
    {
        if (src is not Player sd || sd.Map is not { } map || target is null) return 0;
        if (KagerouOboroSkills.Double(map, sd, rnd) is var d and > 1) return d;
        return GunslingerSkills.ChainAction(map, sd, target, rnd);
    }

    /// <summary>battle_calc_skill_base_damage: KO_HAPPOKUNAI. Null for other skills.</summary>
    public static long? SkillBaseDamage(BattleUnit src, int skillId, int lv) => KagerouOboroSkills.BaseDamage(src, skillId, lv);

    /// <summary>battle_calc_misc_attack: NJ_ZENYNAGE, NJ_ISSEN, KO_MUCHANAGE. Null for other skills.</summary>
    public static long? MiscDamage(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, ref int div, ref int flag) =>
        NinjaSkills.MiscDamage(src, target, data, rnd, skillId, lv, ref div, ref flag)
        ?? KagerouOboroSkills.MiscDamage(src, target, data, rnd, skillId, lv);

    /// <summary>battle_status_block_damage: Tatamigaeshi, Utsusemi / Mirror Image, Meikyousisui. True = blocked.</summary>
    public static bool BlockDamage(Unit target, int flag, int skillId)
    {
        if (target.Sc.Empty || target.Map is not { } map) return false;
        return NinjaSkills.Block(map, target, flag, skillId) || KagerouOboroSkills.Block(map, target);
    }

    /// <summary>battle_attack_sc_bonus: SC_ZENKAI's equip ATK (battle.cpp:4618-4623).</summary>
    public static int EquipAtkAdd(Unit? src, int weaponElement) => KagerouOboroSkills.ZenkaiAtk(src, weaponElement);

    /// <summary>battle_attack_sc_bonus: SC_HEAT_BARREL's ATK rate (battle.cpp:4650-4653).</summary>
    public static int AtkRate(Unit? src) => RebellionSkills.AtkRate(src);

    /// <summary>battle_attr_fix on the target: SC_ANTI_M_BLAST (battle.cpp:678-684).</summary>
    public static int AttrRatio(StatusChanges? tsc, int atkElem) => tsc is null || tsc.Empty ? 0 : RebellionSkills.AttrRatio(tsc, atkElem);

    /// <summary>battle_calc_damage: SC_P_ALTER's barrier (battle.cpp:1380-1389).</summary>
    public static void Barrier(Unit target, ref long damage)
    {
        if (!target.Sc.Empty && target.Map is { } map) RebellionSkills.PlatinumAlter(map, target, ref damage);
    }

    /// <summary>skill_attack: SC_GENSOU on a magic hit (skill.cpp:2896-2903). The damage the target keeps.</summary>
    public static long MagicHitTaken(MapInstance map, Unit src, Unit bl, long damage, int div, long tick) =>
        KagerouOboroSkills.Gensou(map, src, bl, damage, div, tick);

    // ---- skill units and timers ----

    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit) =>
        GunslingerSkills.UnitOnPlace(map, g, u, ss, bl, tick)
        || NinjaSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit)
        || KagerouOboroSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit)
        || RebellionSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit);

    public static void OnOut(MapInstance map, Unit bl) => NinjaSkills.OnOut(map, bl);

    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick) =>
        RebellionSkills.PositionalTimer(map, src, skl, tick);

    /// <summary>skill_consume_requirement: Throw Zeny pays its zeny with the hit (skill.cpp:9667-9669).</summary>
    public static bool KeepsZeny(int skillId) => skillId == NinjaSkills.NJ_ZENYNAGE;
}
