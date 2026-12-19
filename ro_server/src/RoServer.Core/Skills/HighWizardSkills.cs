// High Wizard skills. Ported from rathena src/map/skills/mage/napalmvulcan.cpp (HW_NAPALMVULCAN), ganbantein.cpp
// (HW_GANBANTEIN), gravitationfield.cpp (HW_GRAVITATION, RENEWAL) and skill_factory_mage.cpp:253-256 (HW_MAGICCRASHER as
// WeaponSkillImpl, HW_MAGICPOWER as StatusSkillImpl) (commit 1c33058), GPL-3.0; plus src/map/battle.cpp:3693 (Magic
// Crasher forced to neutral, Battle/WeaponAttack.cs) and 5471-5479 (RENEWAL: a MATK roll added to its weapon ATK);
// src/map/status.cpp:10923-10924 (SC_MAGICPOWER val3 = 5% a level) and 6330-6334 (the RENEWAL MATK rate, the status lasts
// its whole duration: skill_toggle_magicpower is pre-renewal only, unit.cpp:2480-2483); src/map/skill.cpp:6826-6829
// (skill_unit_onplace_timer: the RENEWAL UNT_GRAVITATION hits from the caster), 11238-11248 (skill_cell_overlap for
// Ganbantein), 1749-1757 (skill_counter_additional_effect: HW_SOULDRAIN SP on a magic kill).
//
// Coverage (High Wizard, job 4010):
//   HW_SOULDRAIN       done (SP = target level * (95 + 15*lv) / 100 on a targeted magic kill; max SP in HighPriestSkills)
//   HW_MAGICCRASHER    done (weapon skill + MATK roll, neutral)
//   HW_MAGICPOWER      done (RENEWAL: +5%*lv MATK for the duration)
//   HW_NAPALMVULCAN    done (splash, RENEWAL ratio 70*lv, curse 5%*lv)
//   HW_GANBANTEIN      done (80%: removes the skill units on the cell; the 20% failure keeps the gems)
//   HW_GRAVITATION     done (RENEWAL: a ground unit whose hits are magic from the caster, ratio 100*lv)
// Ganbantein shows its position effect only on success (skill.cpp:5427, ganbantein.cpp:17).
// Soul Drain stands a sitting caster up (pc_setstand, skill.cpp:1754).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The High Wizard sc_type values (status.hpp).</summary>
public static class HighWizardSc
{
    public const int MagicPower = 118;
}

public static class HighWizardSkills
{
    public const int HW_SOULDRAIN = 364, HW_MAGICCRASHER = 365, HW_MAGICPOWER = 366, HW_NAPALMVULCAN = 400, HW_GANBANTEIN = 483,
        HW_GRAVITATION = 484;
    private const int InfGroundSkill = 0x02;

    public static void Register(Action<SkillImpl> add)
    {
        add(new WeaponSkillImpl(HW_MAGICCRASHER));
        add(new StatusSkillImpl(HW_MAGICPOWER));
        add(new NapalmVulcan());
        add(new Ganbantein());
        add(new GravitationField());
    }

    /// <summary>status_change_start's val setup for SC_MAGICPOWER (status.cpp:10923-10924).</summary>
    public static void StartValues(int type, int val1, ref int val3)
    {
        if (type == HighWizardSc.MagicPower) val3 = 5 * val1; // MATK% increase
    }

    /// <summary>status_calc_bl_main RENEWAL: Mystical Amplification's MATK % (status.cpp:6330-6334).</summary>
    public static void MagicPowerMatk(StatusChanges sc, ref int matkMin, ref int matkMax)
    {
        if (sc.Get(HighWizardSc.MagicPower) is not { } mp) return;
        matkMin += matkMin * mp.Val3 / 100;
        matkMax += matkMax * mp.Val3 / 100;
    }

    /// <summary>battle_calc_weapon_attack RENEWAL: Magic Crasher adds a MATK roll to the weapon ATK (battle.cpp:5471-5479).</summary>
    public static int MagicCrasherAtk(StatusData s, IBattleRandom rnd) =>
        s.MatkMax > s.MatkMin ? s.MatkMin + rnd.Next(s.MatkMax - s.MatkMin) : s.MatkMin;

    /// <summary>skill_counter_additional_effect: Soul Drain gives SP for a targeted magic kill (skill.cpp:1749-1757).</summary>
    public static void SoulDrain(MapInstance map, Unit src, Unit bl, int skillId, int attackType)
    {
        if (src is not Player sd || skillId <= 0 || (attackType & (int)BattleFlagType.Magic) == 0 || !bl.IsDead) return;
        if (map.Data?.Skills.Get(skillId) is not { } s || (s.Inf & (InfGroundSkill | InfSelfSkill)) != 0) return;
        if (SkillTree.Check(sd, HW_SOULDRAIN) is not (var rate and > 0)) return;
        if (Sitting.IsSitting(sd)) Sitting.SetStand(map, sd, true); // stuck in the attacking animation while sitting (skill.cpp:1754)
        UnitSkill.NoDamage(map, src, bl, HW_SOULDRAIN, rate);
        var before = sd.Character.Sp;
        PlayerCommands.Heal(map, sd, 0, SkillHelpers.Level(bl) * (95 + 15 * rate) / 100);
        if (sd.Character.Sp > before) sd.Send(new ZcRecovery { Type = Sp.Sp_, Amount = sd.Character.Sp - before }); // status_heal flag 2
    }

    /// <summary>skill_unit_onplace_timer UNT_GRAVITATION (skill.cpp:6826-6829, RENEWAL): a hit from the caster.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != HW_GRAVITATION) return false;
        if (map.Data!.Skills.Get(g.SkillId) is not { } sk) return true;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(sk)) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0);
        return true;
    }

    public sealed class NapalmVulcan() : SplashSkillImpl(HW_NAPALMVULCAN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 70 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Curse, 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class Ganbantein() : SkillImpl(HW_GANBANTEIN)
    {
        [ThreadStatic] private static bool _failed;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _failed = false;
            if (map.Random.Next(100) < 80)
            {
                UnitSkill.PosEffect(map, src, SkillId, lv, x, y, tick); // only on success (ganbantein.cpp:17)
                var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv) != 0 ? 1 : 0; // a bool in rathena
                SkillUnits.RemoveUnitsInArea(map, x - i, y - i, x + i, y + i);
                return;
            }
            if (src is Player sd) UnitSkill.Fail(sd, SkillId);
            _failed = true; // SKILL_NOCONSUME_REQ
        }

        public override bool SkipConsume(Unit src) => _failed;
    }

    public sealed class GravitationField() : SkillImpl(HW_GRAVITATION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }
}
