// Stalker skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/thief/skill_factory_thief.cpp:281-288 (ST_PRESERVE as StatusSkillImpl, SkillStealth,
//   SkillDivestAll, SkillCounterInstinct); thief/stealth.cpp, divestall.cpp, counterinstinct.cpp;
//   src/map/skill.cpp skill_strip_equip 2103-2110, 2148, 2179-2181 (the ST_FULLSTRIP rate, duration and the four
//   pieces, Skills/EquipBreak.cs);
//   src/map/status.cpp: status_check_skilluse 2210-2211 (only ST_CHASEWALK under OPTION_CHASEWALK), SC_CHASEWALK2's
//   STR 6763-6764, the SC_CHASEWALK slow 8064-8065 / 8088-8089, SC_CHASEWALK start 11258-11265 and timer 14178-14189,
//   SC_REJECTSWORD start 11434-11438;
//   src/map/battle.cpp:5176-5194 (SC_REJECTSWORD in battle_calc_weapon_final_atk_modifiers).
// SC_PRESERVE's effect (Plagiarism keeps the copied skill) is in Skills/RogueSkills.cs.
// Coverage (Stalker, job 4018):
//   ST_CHASEWALK     done (toggle; SC_CHASEWALK: Cloak + ChaseWalk options, slow 35-5*lv, SP 10+2*lv every interval
//                         (x5 on GvG / battleground maps), SC_CHASEWALK2 STR bonus 1<<(lv-1) after the first interval)
//   ST_REJECTSWORD   done (SC_REJECTSWORD: 15*lv% to halve a dagger / sword hit and send it back, 3 times)
//   ST_PRESERVE      done (SC_PRESERVE)
//   ST_FULLSTRIP     done (weapon, shield, armor and helm; nothing when all four are chemically protected)
// The Soul Linker (SL_ROGUE) bonuses: Chase Walk 40 faster (status.cpp:11261-11262), SC_CHASEWALK2 ten times longer
// (status.cpp:14183-14185). ST_CHASEWALK's instant cancel cast time is
// pre-renewal only (unit.cpp:2404-2408).
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.UnitOption;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Stalker sc_type values (status.hpp).</summary>
public static class StalkerSc
{
    public const int ChaseWalk = 124, RejectSword = 125, ChaseWalk2 = 596;
}

public static class StalkerSkills
{
    public const int ST_CHASEWALK = 389, ST_REJECTSWORD = 390, ST_PRESERVE = 475, ST_FULLSTRIP = 476;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Stealth());
        add(new CounterInstinct());
        add(new StatusSkillImpl(ST_PRESERVE));
        add(new DivestAll());
    }

    public sealed class Stealth() : SkillImpl(ST_CHASEWALK)
    {
        private bool _noConsume;

        public override bool SkipConsume(Unit src) { var r = _noConsume; _noConsume = false; return r; }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target.Sc.Has(StalkerSc.ChaseWalk))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, -1, StatusChange.End(map, target, StalkerSc.ChaseWalk)); // hide skill-scream animation
                _noConsume = true; // SKILL_NOCONSUME_REQ
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, -1,
                StatusChange.ScStart1(map, src, target, StalkerSc.ChaseWalk, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class CounterInstinct() : StatusSkillImpl(ST_REJECTSWORD)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.AutoCounter, lv * 15, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class DivestAll() : SkillImpl(ST_FULLSTRIP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            var tsc = target.Sc;
            // special message when trying to use strip on FCP
            if (sd is not null && tsc.Has(StripSc.CpWeapon) && tsc.Has(StripSc.CpHelm) && tsc.Has(StripSc.CpArmor) && tsc.Has(StripSc.CpShield))
            {
                PaladinSkills.SkillMsg(sd, 0x28); // clif_gospel_info(sd, 0x28) (divestall.cpp:20-24)
                return;
            }
            var stripped = EquipBreak.Strip(map, src, target, SkillId, lv);
            if (stripped) UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
            if (sd is not null && !stripped) UnitSkill.Fail(sd, SkillId); // nothing stripped
        }
    }

    /// <summary>status_change_start's val setup for SC_CHASEWALK and SC_REJECTSWORD. True when handled.</summary>
    public static bool StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick,
        ref int tickTime)
    {
        switch (type)
        {
            case StalkerSc.ChaseWalk: // status.cpp:11258-11265
                val2 = (int)(tick > 0 ? tick : 10000); // interval at which SP is drained
                val3 = 35 - 5 * val1; // speed adjustment
                if (SoulLinkerSkills.HasSpirit(bl, SoulLinkerSkills.SL_ROGUE)) val3 -= 40; // status.cpp:11261-11262
                val4 = 10 + val1 * 2; // SP cost
                if (map.World is { } w && (WoeBattle.FlagGvg2(w, map.Name) || w.MapFlags.On(map.Name, MapFlags.Battleground))) val4 *= 5;
                tickTime = val2; // the status timer runs at the interval (status_change_timer 14178-14189)
                return true;
            case StalkerSc.RejectSword: // status.cpp:11434-11438
                val2 = 15 * val1; // reflect chance
                val3 = 3; // reflections
                tick = StatusChange.Infinite;
                return true;
        }
        return false;
    }

    /// <summary>status_change_timer for SC_CHASEWALK: the SP drain and SC_CHASEWALK2. The next interval, 0 to end, null = not ours.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != StalkerSc.ChaseWalk) return null;
        if (!StatusChange.Charge(map, bl, 0, e.Val4)) return 0; // not enough SP to continue
        if (!bl.Sc.Has(StalkerSc.ChaseWalk2))
            StatusChange.ScStart1(map, bl, bl, StalkerSc.ChaseWalk2, 100, 1 << (e.Val1 - 1),
                (SoulLinkerSkills.HasSpirit(bl, SoulLinkerSkills.SL_ROGUE) ? 10 : 1) * UnitSkill.Time2(map, ST_CHASEWALK, e.Val1)); // SL bonus x10 (status.cpp:14183-14185)
        return e.Val2;
    }

    /// <summary>status_calc_str: SC_CHASEWALK2's val1.</summary>
    public static int Str(StatusChanges sc) => sc.Get(StalkerSc.ChaseWalk2)?.Val1 ?? 0;

    /// <summary>status_calc_speed's slow value: SC_CHASEWALK's val3.</summary>
    public static int Slow(StatusChanges sc) => sc.Get(StalkerSc.ChaseWalk)?.Val3 ?? 0;

    /// <summary>status_check_skilluse: under OPTION_CHASEWALK only ST_CHASEWALK can be used.</summary>
    public static bool Allows(Unit src, int skillId) => (StatusChange.Option(src) & OptionChasewalk) == 0 || skillId == ST_CHASEWALK;

    /// <summary>
    /// battle_calc_weapon_final_atk_modifiers' SC_REJECTSWORD: a dagger or sword hit (any hit of a non-player) may be
    /// halved and sent back to the attacker.
    /// </summary>
    public static Damage RejectSword(MapInstance map, Unit src, Unit target, Damage wd, long tick)
    {
        if (wd.Damage1 == 0 || target.Sc.Get(StalkerSc.RejectSword) is not { } rs) return wd;
        if (src is Player sd && !(sd.Status.WeaponType1 is WDagger or W1hSword || sd.Status.Weapon == W2hSword)) return wd;
        if (map.Random.Next(100) >= rs.Val2) return wd;
        var damage = wd.Damage1 * 50 / 100;
        UnitSkill.NoDamage(map, target, target, ST_REJECTSWORD, rs.Val1);
        Combat.ClifDamage(map, target, src, tick, 0, 0, damage, 0, DamageType.Normal, 0, false);
        Combat.BattleDamage(map, target, src, damage, wd.Div, DamageLevel.Def, tick); // battle_fix_damage
        var result = wd with { Damage1 = damage };
        if (target.IsDead) return result;
        if (--rs.Val3 <= 0) StatusChange.End(map, target, StalkerSc.RejectSword);
        return result;
    }

    /// <summary>The SkillDamage form of RejectSword for weapon skills.</summary>
    public static SkillDamage RejectSword(MapInstance map, Unit src, Unit target, SkillDamage wd, long tick)
    {
        var d = RejectSword(map, src, target, new Damage(wd.Damage1, wd.Damage2, wd.Type, wd.Level, wd.Div, wd.Amotion, wd.Dmotion), tick);
        return d.Damage1 == wd.Damage1 ? wd : wd with { Damage1 = d.Damage1 };
    }
}
