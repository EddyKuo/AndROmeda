// The item bonuses that change a player's skill costs and timings. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp skill_vfcastfix 10276-10310 (bVariableCastrate, bFixedCastrate, bVariableCast, bFixedCast and their
//     bonus2 per-skill forms), skill_delayfix 10467-10480 (bDelayrate, bSkillDelay),
//     skill_get_requirement 9783-9800 (bSkillUseSPrate, bSkillUseSP);
//   src/map/pc.cpp pc_get_skillcooldown 7314-7319 (bSkillCooldown), pc_skillheal_bonus 9607-9635 (bHealPower, bonus2 bSkillHeal),
//     pc_skillheal2_bonus 9637-9651 (bHealPower2, bonus2 bSkillHeal2), used by skill_calc_heal 641-655.
// skill_dummy2skill_id in the heal bonuses: SkillDummy.cs.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Skills;

public static class SkillItemBonus
{
    /// <summary>The value of the first entry for the skill (the per-skill vectors keep one entry per id).</summary>
    public static int Find(List<ItemBonus> list, int skillId)
    {
        foreach (var it in list)
            if (it.Id == skillId) return it.Val;
        return 0;
    }

    /// <summary>skill_vfcastfix, "Additive Variable Cast bonus adjustments by items" (skill.cpp:10276-10310).</summary>
    // Ported from rathena src/map/skill.cpp:10276-10310 (commit 1c33058), GPL-3.0
    public static void VfCast(Unit bl, int skillId, int castNoDex, ref double time, ref int fixedTime, ref int reduceCastRate, ref int fixcastR)
    {
        if (bl is not Player p || (castNoDex & 4) != 0) return;
        var b = StatusCalcPort.BonusOf(p);
        if (b.VarCastRate != 0) reduceCastRate += b.VarCastRate; // bonus bVariableCastrate
        if (b.FixCastRate != 0) fixcastR -= b.FixCastRate; // bonus bFixedCastrate
        if (b.AddVarCast != 0) time += b.AddVarCast; // bonus bVariableCast
        if (b.AddFixCast != 0) fixedTime += b.AddFixCast; // bonus bFixedCast
        fixedTime += Find(b.SkillFixCast, skillId); // bonus2 bSkillFixedCast
        time += Find(b.SkillVarCast, skillId); // bonus2 bSkillVariableCast
        reduceCastRate += Find(b.SkillCastRate, skillId); // bonus2 bVariableCastrate
        foreach (var it in b.SkillFixCastRate)
            if (it.Id == skillId) { fixcastR = Math.Max(fixcastR, it.Val); break; } // bonus2 bFixedCastrate
    }

    /// <summary>skill_delayfix: bDelayrate adds to the delay reduction, bSkillDelay to the time (skill.cpp:10467-10480).</summary>
    public static void Delay(Unit bl, int skillId, int delayNoDex, ref double time, ref int delay)
    {
        if (bl is not Player p || (delayNoDex & 4) != 0) return;
        var b = StatusCalcPort.BonusOf(p);
        delay += b.DelayRate; // bonus bDelayRate
        time += Find(b.SkillDelay, skillId); // bonus2 bSkillDelay
    }

    /// <summary>pc_get_skillcooldown: bonus2 bSkillCooldown (pc.cpp:7314-7319).</summary>
    public static int Cooldown(Player sd, int skillId) => Find(StatusCalcPort.BonusOf(sd).SkillCooldown, skillId);

    /// <summary>skill_get_requirement: bSkillUseSP subtracts, bSkillUseSPrate scales, capped to SHRT_MAX (skill.cpp:9783-9800).</summary>
    public static int Sp(Player sd, int skillId, int sp, int reproduceSkillId)
    {
        var b = StatusCalcPort.BonusOf(sd);
        var rate = 100 - Find(b.SkillUseSpRate, skillId);
        sp -= Find(b.SkillUseSp, skillId);
        if (skillId == reproduceSkillId) sp += sp * 30 / 100; // a reproduced skill costs 30% more (skill.cpp:9797-9798)
        return Math.Clamp(sp * rate / 100, 0, short.MaxValue);
    }

    /// <summary>pc_skillheal_bonus of the healer plus pc_skillheal2_bonus of the target: the % added to hp_bonus in skill_calc_heal.</summary>
    // Ported from rathena src/map/pc.cpp:9607-9651 (commit 1c33058), GPL-3.0
    public static int HealRate(World.GameData data, Player? sd, Player? tsd, int skillId)
    {
        skillId = SkillDummy.ToSkillId(data.Skills, skillId); // pc.cpp:9612, 9641
        var bonus = 0;
        if (sd is not null)
        {
            var b = StatusCalcPort.BonusOf(sd);
            var add = b.AddHealRate;
            if (add != 0)
            {
                var mask = data.Battle.Get("skill_add_heal_rate", 487);
                var bit = skillId switch
                {
                    SkillIds.AL_HEAL => 1, SkillIds.PR_SANCTUARY => 2, SkillIds.AM_POTIONPITCHER => 4, SkillIds.CR_SLIMPITCHER => 8,
                    SkillIds.BA_APPLEIDUN => 16, ArchBishopSkills.AB_CHEAL => 32, ArchBishopSkills.AB_HIGHNESSHEAL => 64,
                    CardinalSkills.CD_MEDIALE_VOTUM => 128, CardinalSkills.CD_DILECTIO_HEAL => 256, _ => 0,
                };
                if (bit != 0 && (mask & bit) == 0) add = 0;
            }
            bonus += add + Find(b.SkillHeal, skillId);
        }
        if (tsd is not null)
        {
            var tb = StatusCalcPort.BonusOf(tsd);
            bonus += tb.AddHeal2Rate + Find(tb.SkillHeal2, skillId);
        }
        return bonus;
    }

    /// <summary>battle_blewcount_bonus: the extra knockback cells bAddSkillBlow gives the skill.</summary>
    // Ported from rathena src/map/battle.cpp:2749-2760 (commit 1c33058), GPL-3.0
    public static int Blow(Player? sd, int skillId)
    {
        if (sd is null) return 0;
        foreach (var it in StatusCalcPort.BonusOf(sd).SkillBlown)
            if (it.Id == skillId) return it.Val;
        return 0;
    }
}
