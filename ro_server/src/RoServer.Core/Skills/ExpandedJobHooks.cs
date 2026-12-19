// The expanded-job hooks (Night Watch, Shinkiro / Shiranui, Spirit Handler): the shared battle, status and skill
// unit code calls these with one line each, so these jobs stay in their own files. Ported from rathena
// (commit 1c33058), GPL-3.0; each job file names its lines.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ExpandedJobHooks
{
    public static void Register(Action<SkillImpl> add)
    {
        NightWatchSkills.Register(add); // NW_*
        ShinkiroSkills.Register(add); // SS_*
        SpiritHandlerSkills.Register(add); // SH_*
    }

    // ---- status_change_start / timer (ThirdJobHooks.cs) ----

    public static void Start(int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        NightWatchSkills.StartValues(type, val1, ref val2, ref val3, ref tick, ref tickTime); // status.cpp:12963-12969
        SpiritHandlerSkills.StartValues(type, val1, ref val2, ref val4, ref tick, ref tickTime); // status.cpp:12990-13006
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e) => SpiritHandlerSkills.Ended(map, bl, e); // status.cpp:14027-14028

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now) =>
        NightWatchSkills.Tick(map, bl, e) ?? SpiritHandlerSkills.Tick(map, bl, e, now); // SC_INTENSIVE_AIM, SC_KI_SUL_RAMPAGE (status.cpp:15168-15204)

    // ---- status calc (StatusChangeCalc.cs, StatusCalcPort.cs) ----

    public static int Batk(StatusChanges sc) => sc.Empty ? 0 : NightWatchSkills.Batk(sc); // SC_INTENSIVE_AIM (status.cpp:7326-7327)

    public static int Critical(StatusChanges sc) => sc.Empty ? 0 : NightWatchSkills.Critical(sc); // SC_INTENSIVE_AIM (status.cpp:7531-7532)

    /// <summary>HIT, FLEE, DEF, MDEF and the trait parts (status_calc_hit, status_calc_patk...).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        NightWatchSkills.Derived(sc, s); // SC_INTENSIVE_AIM HIT, SC_HIDDEN_CARD P.ATK
        SpiritHandlerSkills.Derived(sc, s); // SC_TEMPORARY_COMMUNION, SC_BLESSING_OF_M_CREATURES
    }

    /// <summary>status_calc_pow .. crt from statuses (status.cpp:7182-7283).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        SpiritHandlerSkills.Stats(sc, s); // SC_MARINE_FESTIVAL, SC_SANDY_FESTIVAL
    }

    /// <summary>status_calc_pc's bonuses from statuses (status.cpp:4871-4912).</summary>
    public static void PcBonus(StatusChanges sc, BonusState b)
    {
        if (sc.Empty) return;
        NightWatchSkills.PcBonus(sc, b); // SC_HIDDEN_CARD (status.cpp:4886-4887)
    }

    /// <summary>status_calc_pc's passives on the base stats (status.cpp:4328-4334).</summary>
    public static void BaseStats(Player p, StatusData s) => s.Con += NightWatchSkills.Con(p); // NW_GRENADE_MASTERY

    // ---- battle (WeaponAttack.cs, Combat.cs) ----

    /// <summary>modifyElement; -1 = no change.</summary>
    public static int Element(Unit? src, int skillId) =>
        NightWatchSkills.Element(src, skillId) is var e and >= 0 ? e : ShinkiroSkills.Element(src, skillId); // the Huuma Shuriken ammo element

    /// <summary>modifyElement of magic skills (MagicAttack.cs).</summary>
    public static int MagicElement(int skillId, int mflag, int ele) => ShinkiroSkills.MagicElement(skillId, mflag, ele);

    /// <summary>modifyElement that looks at the caster's statuses (the Hyun Rok colours).</summary>
    public static int Element(Unit? src, int skillId, int ele) => SpiritHandlerSkills.Element(src, skillId, ele);

    /// <summary>is_attack_critical's skill switch: true = this hit cannot crit.</summary>
    public static bool NoCritical(Player? sd, int skillId) => NightWatchSkills.NoCritical(sd, skillId);

    /// <summary>attack_ignores_def's skill switch (battle.cpp:3346-3361) and NK_IGNOREDEFENSE of these jobs' skills (3383).</summary>
    public static bool IgnoresDef(Player? sd, Data.SkillData? sk) =>
        sk is not null && (NightWatchSkills.IgnoresDef(sd, sk.Id) || (IsExpandedSkill(sk.Id) && sk.Nk.Contains("IgnoreDefense")));

    /// <summary>battle_range_type: always BF_LONG.</summary>
    public static bool LongRange(int skillId) => NightWatchSkills.LongRange(skillId) || ShinkiroSkills.LongRange(skillId) == true;

    /// <summary>battle_range_type: always BF_SHORT.</summary>
    public static bool ShortRange(int skillId) => ShinkiroSkills.LongRange(skillId) == false;

    /// <summary>battle_attack_sc_bonus: the RE_ALLATK_ADDRATE of these statuses.</summary>
    public static int AtkScBonusRate(Unit? src, int flag) => src is null || src.Sc.Empty ? 0 : NightWatchSkills.AtkScBonusRate(src, flag);

    /// <summary>battle_weapon_attack after the hit: autocasts.</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Sc.Empty) return;
        NightWatchSkills.AfterWeaponHit(map, src, target, tick); // SC_AUTO_FIRING_LAUNCHER (battle.cpp:7638-7740)
    }

    /// <summary>battle_calc_damage's target statuses (SC_SHADOW_CLOCK).</summary>
    public static long TargetDamage(Unit target, long damage, int flag) => target.Sc.Empty ? damage : ShinkiroSkills.TargetDamage(target, damage, flag);

    /// <summary>status_calc_speed haste values (SC_SHADOW_CLOCK).</summary>
    public static int Haste(StatusChanges sc) => sc.Empty ? 0 : ShinkiroSkills.Haste(sc);

    // ---- requirements ----

    /// <summary>skill_get_requirement / battle_consume_ammo: extra ammo.</summary>
    public static int ExtraAmmo(Player sd, int skillId) => NightWatchSkills.ExtraAmmo(sd, skillId);

    // ---- skill units and timers (ThirdJobExtras.cs, UnitSkill.cs) ----

    public static void PlaceLimit(MapInstance map, int skillId, int lv, ref long limit) => NightWatchSkills.PlaceLimit(map, skillId, lv, ref limit);

    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit) =>
        NightWatchSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) || ShinkiroSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit)
        || SpiritHandlerSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit); // UNT_HYUN_ROKS_BREEZE (skill.cpp:7593-7595)

    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick) =>
        NightWatchSkills.PositionalTimer(map, src, skl, tick);

    /// <summary>skill_castend_pos2's list of skills that show their own effect.</summary>
    public static bool NoPosEffect(int skillId) => NightWatchSkills.NoPosEffect(skillId);

    private static bool IsExpandedSkill(int skillId) =>
        skillId is >= NightWatchSkills.NW_P_F_I and <= NightWatchSkills.NW_MISSION_BOMBARD
            or NightWatchSkills.NW_WILD_SHOT or NightWatchSkills.NW_MIDNIGHT_FALLEN
            or >= ShinkiroSkills.SS_TOKEDASU and <= ShinkiroSkills.SS_ANKOKURYUUAKUMU
            or >= SpiritHandlerSkills.SH_MYSTICAL_CREATURE_MASTERY and <= SpiritHandlerSkills.SH_BLESSING_OF_MYSTICAL_CREATURES
            or SpiritHandlerSkills.SH_CHUL_HO_BATTERING or SpiritHandlerSkills.SH_HYUN_ROK_SPIRIT_POWER;
}
