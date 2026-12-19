// High Priest skills. Ported from rathena src/map/skills/acolyte/assumptio.cpp (HP_ASSUMPTIO), basilica.cpp
// (HP_BASILICA, the RENEWAL self status) and skill_factory_acolyte.cpp (commit 1c33058), GPL-3.0; plus
// src/map/status.cpp:7776-7779 (SC_ASSUMPTIO DEF +50 a level, RENEWAL), 4817-4827 (SC_BASILICA: +5% a level against Dark
// and Undead, +3% a level holy magic, RENEWAL), 3353-3354 (HP_MEDITATIO / HW_SOULDRAIN max SP rate), 4659-4660 and
// 4675-4676 (HP_MANARECHARGE: -4% SP cost a level, never below 0); src/map/skill.cpp:549-550, 590-597 (HP_MEDITATIO
// +2% heal a level for Highness Heal and the default heals, RENEWAL) and 685-688 (SC_ASSUMPTIO +2% heal received a level).
//
// Coverage (High Priest, job 4009):
//   HP_ASSUMPTIO     done (fails on a monster when cast by a player; DEF +50*lv; heals received +2%*lv)
//   HP_BASILICA      done (RENEWAL self status; the pre-renewal cell, unit and cast checks are not used in RENEWAL)
//   HP_MEDITATIO     done (heal bonus, max SP +1%*lv here; the SP regen +3%*lv is in Status/NaturalHeal.cs)
//   HP_MANARECHARGE  done (dsprate -4*lv)
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>The High Priest sc_type values (status.hpp).</summary>
public static class HighPriestSc
{
    public const int Assumptio = 115, Basilica = 116;
}

public static class HighPriestSkills
{
    public const int HP_ASSUMPTIO = 361, HP_BASILICA = 362, HP_MEDITATIO = 363, HP_MANARECHARGE = 481, HW_SOULDRAIN = 364;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Assumptio());
        add(new StatusSkillImpl(HP_BASILICA)); // basilica.cpp: RENEWAL castendNoDamageId is StatusSkillImpl's
    }

    /// <summary>status_calc_def: SC_ASSUMPTIO (status.cpp:7776-7779, RENEWAL).</summary>
    public static int Def(StatusChanges sc) => sc.Get(HighPriestSc.Assumptio) is { } a ? a.Val1 * 50 : 0;

    /// <summary>status_calc_pc's SC_BASILICA (status.cpp:4817-4827, RENEWAL) and HP_MANARECHARGE (4659-4660).</summary>
    public static void PcBonus(Player p, BonusState b)
    {
        if (p.Sc.Get(HighPriestSc.Basilica) is { } bas)
        {
            var i = bas.Val1 * 5;
            b.RightWeapon.AddEle[EleDark] += i; // left_cardfix_to_right is on (player.conf): only the right hand
            b.RightWeapon.AddEle[EleUndead] += i;
            b.MagicAtkEle[EleHoly] += bas.Val1 * 3;
        }
        if (SkillTree.Check(p, HP_MANARECHARGE) is var mr and > 0)
        {
            b.DspRate -= 4 * mr;
            if (b.DspRate < 0) b.DspRate = 0; // underflow protection (status.cpp:4675-4676)
        }
    }

    /// <summary>status_get_spbonus(STATUS_BONUS_RATE): HP_MEDITATIO +1% and HW_SOULDRAIN +2% a level (status.cpp:3353-3356).</summary>
    public static int MaxSpRate(Player p) => SkillTree.Check(p, HP_MEDITATIO) + 2 * SkillTree.Check(p, HW_SOULDRAIN);

    /// <summary>
    /// skill_calc_heal's hp_bonus for HP_MEDITATIO (skill.cpp:549-550 Highness Heal, 590-597 the default heals) and the
    /// target's SC_ASSUMPTIO (685-688). Sanctuary and the Cardinal heals have their own branches.
    /// </summary>
    public static int HealBonus(BattleUnit src, BattleUnit? target, int skillId)
    {
        var bonus = 0;
        var defaultBranch = skillId is not (SkillIds.PR_SANCTUARY or 670 /* NPC_EVILLAND */ or 5040 or 5041 /* SU_ shrimps */
            or 5418 /* SOA_TALISMAN_OF_PROTECTION */ or CardinalSkills.CD_MEDIALE_VOTUM or CardinalSkills.CD_DILECTIO_HEAL);
        if (defaultBranch && src.Unit is Player sd) bonus += 2 * SkillTree.Check(sd, HP_MEDITATIO);
        if (target?.Unit is { } t && skillId is not (670 or 322 /* BA_APPLEIDUN */) && t.Sc.Get(HighPriestSc.Assumptio) is { } a)
            bonus += a.Val1 * 2;
        return bonus;
    }

    public sealed class Assumptio() : StatusSkillImpl(HP_ASSUMPTIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && target is Mob)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }
}
