// Champion skills. Ported from rathena src/map/skills/acolyte/ragingpalmstrike.cpp (CH_PALMSTRIKE), glacierfist.cpp
// (CH_TIGERFIST), chaincrushcombo.cpp (CH_CHAINCRUSH), zen.cpp (CH_SOULCOLLECT) and skill_factory_acolyte.cpp
// (commit 1c33058), GPL-3.0; plus src/map/skill.cpp:2331-2352 (skill_is_combo), 2373-2378 (skill_combo_toggle_inf:
// Asura shown as a self skill after Chain Crush), 2445-2482 (skill_combo: the Champion windows, RENEWAL), 2908-2915 (Palm
// Strike pushes back even when the hit does nothing), 3875-3886 (the Palm Strike timer: a hidden target or caster is only
// knocked back), 8435-8453 and 8461-8470 (castbegin combo checks, RENEWAL: Tiger Fist only after Combo Finish),
// 10404-10417 (the combo delay reduced by AGI / DEX); src/map/unit.cpp:2387-2392 (Asura without cast time after Chain
// Crush).
//
// Coverage (Champion, job 4016):
//   CH_PALMSTRIKE   done (DMG_ENDURE display, the hit 1 s + aMotion later; RENEWAL ratio 200 + 100*lv + STR, level mod)
//   CH_TIGERFIST    done (combo after Combo Finish; RENEWAL ratio 500 + 150*lv, SC_GT_ENERGYGAIN +50%; SC_ANKLE by AGI)
//   CH_CHAINCRUSH   done (combo after Combo Finish or Tiger Fist; RENEWAL ratio 200*lv; opens the Asura window)
//   CH_SOULCOLLECT  done (5 spheres, more under SC_RAISINGDRAGON)
// SC_SPIRIT SL_MONK (combo skills cost 2 SP, skill.cpp:9988-9991) is in SoulLinkerSkills.AdjustSp.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Skills;

public static class ChampionSkills
{
    public const int CH_PALMSTRIKE = 370, CH_TIGERFIST = 371, CH_CHAINCRUSH = 372, CH_SOULCOLLECT = 401;

    public static void Register(Action<SkillImpl> add)
    {
        add(new RagingPalmStrike());
        add(new GlacierFist());
        add(new ChainCrushCombo());
        add(new Zen());
    }

    /// <summary>skill_is_combo: Tiger Fist and Chain Crush (skill.cpp:2335-2336).</summary>
    public static bool IsCombo(int skillId) => skillId is CH_TIGERFIST or CH_CHAINCRUSH;

    /// <summary>The combo part of skill_check_condition_castbegin (skill.cpp:8435-8453, RENEWAL). Null = not a Champion skill.</summary>
    public static bool? CheckCombo(StatusChangeEntry? combo, int skillId) => skillId switch
    {
        CH_TIGERFIST => combo?.Val1 == SkillIds.MO_COMBOFINISH,
        CH_CHAINCRUSH => combo is not null && (combo.Val1 == SkillIds.MO_COMBOFINISH || combo.Val1 == CH_TIGERFIST),
        _ => null,
    };

    /// <summary>skill_combo for a Champion (skill.cpp:2445-2482, RENEWAL): does the skill just used open a window.</summary>
    public static bool? OpensCombo(Player sd, int skillId)
    {
        var balls = sd.SkillState.SpiritBall;
        bool Asura(int need) => SkillTree.Check(sd, SkillIds.MO_EXTREMITYFIST) > 0 && balls >= need && sd.Sc.Has(MonkSc.ExplosionSpirits);
        return skillId switch
        {
            SkillIds.MO_COMBOFINISH => SkillTree.Check(sd, CH_TIGERFIST) > 0 && balls >= 1
                                       || SkillTree.Check(sd, CH_CHAINCRUSH) > 0 && balls >= 2 || Asura(4),
            CH_TIGERFIST => SkillTree.Check(sd, CH_CHAINCRUSH) > 0 && balls >= 2,
            CH_CHAINCRUSH => Asura(1),
            _ => null,
        };
    }

    /// <summary>SC_GT_ENERGYGAIN: half as much again on the combo skills (ragingthrust.cpp:33-34 and its neighbours).</summary>
    internal static void EnergyGain(Unit src, ref int ratio)
    {
        if (src.Sc.Has(SuraSc.GtEnergyGain)) ratio += ratio * 50 / 100;
    }

    /// <summary>The CH_PALMSTRIKE timer skill (skill.cpp:3875-3886): a hidden target or caster is only pushed back.</summary>
    public static void PalmStrikeTimer(MapInstance map, Unit src, Unit target, int lv, int type, int flag, long tick)
    {
        if ((StatusChange.Option(target) & OptionHide) != 0 || (StatusChange.Option(src) & OptionHide) != 0)
        {
            Knockback.Blown(map, src, target, map.Data!.Skills.Get(CH_PALMSTRIKE)?.GetBlewCount(lv) ?? 0, -1, BlownFlag.None);
            return;
        }
        SkillAttack.Attack(map, (BattleFlagType)type, src, src, target, CH_PALMSTRIKE, lv, tick, flag);
    }

    public sealed class RagingPalmStrike() : SkillImpl(CH_PALMSTRIKE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var amotion = Combat.StatusOf(src).Amotion;
            Combat.ClifDamage(map, src, target, tick, amotion, 0, -1, 1, DamageType.Endure, 0, false); // display an absorbed damage attack
            SkillTimers.Add(map, src, tick + 1000 + amotion, target.Id, 0, 0, SkillId, lv, (int)BattleFlagType.Weapon, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 + 100 * lv + src.Status.Str;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class GlacierFist() : WeaponSkillImpl(CH_TIGERFIST)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 400 + 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit is { } u) EnergyGain(u, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            long basetime = UnitSkill.Time(map, SkillId, lv);
            long mintime = 15 * (SkillHelpers.Level(src) + 100);
            if (target is Mob m && (m.Mode & MobMode.StatusImmune) != 0) basetime /= 5;
            basetime = Math.Max(basetime * Combat.StatusOf(target).Agi / -200 + basetime, mintime);
            StatusChange.ScStart1(map, src, target, Sc.Ankle, (1 + lv) * 10, 0, basetime);
        }
    }

    public sealed class ChainCrushCombo() : WeaponSkillImpl(CH_CHAINCRUSH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit is { } u) EnergyGain(u, ref ratio);
        }
    }

    public sealed class Zen() : SkillImpl(CH_SOULCOLLECT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var limit = 5 + (sd.Sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            for (var i = 0; i < limit; i++) SpiritBalls.Add(map, sd, UnitSkill.Time(map, SkillId, lv), limit);
        }
    }
}
