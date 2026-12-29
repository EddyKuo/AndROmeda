// Activity Points (AP), the 4th-job resource. Ported from rathena (commit 1c33058), GPL-3.0:
//   status.cpp status_calc_maxap_pc 3611-3643 with status_get_apbonus 3425-3469 (no skill or status-change bonus in
//     rathena yet) and status_get_apbonus_equip 3476-3482 (bMaxAPrate); status_calc_pc_sub 4373-4379 (ap_rate, max_ap);
//     status_calc_bl_ 6494-6505 and 6688-6691 (clamp AP, SP_MAXAP / SP_AP updates);
//     status_heal 1803-1880 (the AP part), status_damage 1543-1546 and 1631 (status_zap of AP);
//   pc.cpp pc_heal 10663-10686 (type 0: clif_updatestatus SP_AP -> ZC_PAR_CHANGE), pc_setparam SP_AP / SP_MAXAP
//     10518-10527; clif.cpp clif_updatestatus 3804-3812 (SP_AP and SP_MAXAP go out as ZC_PAR_CHANGE, not
//     ZC_LONGPAR_CHANGE, for PACKETVER_MAIN_NUM >= 20200916);
//   skill.cpp skill_get_requirement 9823-9828 (ApCost / ApRateCost), skill_check_condition_castbegin 9258-9261
//     (USESKILL_FAIL_AP_INSUFFICIENT), skill_consume_hpspap 3531-3544, skill_castend_id 5019-5054 and
//     skill_castend_pos 5309-5323 (GiveAp, with the Troubadour/Trouvere, Crescive Bolt, Hyun Rok Cannon and
//     Windhawk trap bonuses).
// There is no natural AP regeneration in rathena: pc_regen and status_natural_heal only touch HP and SP, and a
// respawn keeps the AP (pc_setrestartvalue 1154, restart_ap_rate 0). AP comes only from skills (GiveAp and the
// skill-specific gains) and goes away only through ApCost. The char columns max_ap / ap already exist
// (db/migrations/0001) and CharStore saves them, so no migration was needed.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

public static class ApPort
{
    public const ushort SpAp = 232, SpMaxAp = 233; // map.hpp:532
    public const int ScTemporaryCommunion = 1009; // status.hpp sc_type

    /// <summary>status_calc_maxap_pc plus the ap_rate / max_ap battle config (status.cpp:3611-3643, 4373-4379).</summary>
    public static int MaxAp(CharacterRow c, JobInfo? job, BonusState b, BattleConfig conf)
    {
        if (job is null) return 1;
        var level = Math.Max(c.BaseLevel, (short)1) - 1;
        double dmax = job.BaseAp[Math.Min(level, job.BaseAp.Length - 1)];
        dmax += b.Ap; // status_get_apbonus STATUS_BONUS_FIX: bMaxAP
        dmax += dmax * (b.ApRate - 100) / 100; // status_get_apbonus_equip: bMaxAPrate (no usable-item rate yet)
        if (dmax < 0) dmax = 0;
        var max = (long)dmax;
        var rate = conf.Get("ap_rate", 100);
        if (rate != 100) max = (long)(rate * (max / 100.0));
        return (int)Math.Clamp(max, 0, conf.Get("max_ap", 200));
    }

    /// <summary>The AP part of status_heal (flag 0) and pc_heal: returns the AP gained.</summary>
    public static int Heal(Player p, int ap)
    {
        var c = p.Character;
        if (c.Hp == 0 || p.IsDead) return 0; // !status->hp
        if (ap < 0)
        {
            Zap(p, ap == int.MinValue ? int.MaxValue : -ap);
            return 0;
        }
        if ((uint)ap > (uint)(c.MaxAp - c.Ap)) ap = Math.Max(0, c.MaxAp - c.Ap);
        if (ap == 0) return 0;
        c.Ap += ap;
        EnterSequence.Par(p, SpAp, c.Ap); // pc_heal type 0: clif_updatestatus(SP_AP)
        return ap;
    }

    /// <summary>status_heal(bl, 0, 0, ap, 0) for any unit: only players have AP.</summary>
    public static int Heal(Units.Unit bl, int ap) => bl is Player p ? Heal(p, ap) : 0;

    /// <summary>status_zap(bl, 0, 0, ap): AP taken, capped at what is left.</summary>
    public static int Zap(Player p, int ap)
    {
        var c = p.Character;
        if (ap <= 0) return 0;
        ap = Math.Min(ap, c.Ap);
        if (ap == 0) return 0;
        c.Ap -= ap;
        EnterSequence.Par(p, SpAp, c.Ap);
        return ap;
    }

    /// <summary>pc_setparam SP_AP (pc.cpp:10518-10520).</summary>
    public static void Set(Player p, int ap)
    {
        p.Character.Ap = Math.Clamp(ap, 0, p.Character.MaxAp);
        EnterSequence.Par(p, SpAp, p.Character.Ap);
    }

    /// <summary>skill_get_requirement's AP (skill.cpp:9823-9828); item skills cost nothing.</summary>
    public static int Requirement(Player p, SkillData s, int lv)
    {
        if (p.SkillState.SkillItem == s.Id && !p.SkillState.SkillItemKeepRequirement) return 0;
        if (Skills.UnitSkill.SwitchesOff(p, s)) return 0; // disabling a skill (skill.cpp:9753-9755)
        lv = Math.Clamp(lv, 1, SkillData.MaxSkillLevel);
        var ap = s.Require.Ap[lv - 1];
        var rate = s.Require.ApRate[lv - 1];
        ap += rate > 0 ? p.Character.Ap * rate / 100 : p.Character.MaxAp * -rate / 100;
        return ap;
    }

    /// <summary>skill_check_condition_castbegin (skill.cpp:9258-9261): not enough AP.</summary>
    public static bool CheckCastBegin(Player p, SkillData s, int lv)
    {
        var ap = Requirement(p, s, lv);
        if (ap <= 0 || p.Character.Ap >= ap) return true;
        Skills.UnitSkill.Fail(p, s.Id, Skills.SkillFail.ApInsufficient);
        return false;
    }

    /// <summary>skill_consume_hpspap's AP (skill.cpp:3543).</summary>
    public static void Consume(Player p, SkillData s, int lv)
    {
        if (Requirement(p, s, lv) is var ap and > 0) Zap(p, ap);
    }

    /// <summary>skill_castend_id's GiveAp (skill.cpp:5019-5054), right after skill_consume_requirement type 1.</summary>
    public static void GiveApId(Player sd, SkillData s, int lv)
    {
        var addAp = s.GiveAp[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1];
        if (addAp <= 0) return;
        switch (s.Id)
        {
            case 5353 or 5355 or 5356 or 5357: // TR_ROSEBLOSSOM, TR_RHYTHMSHOOTING, TR_METALIC_FURY, TR_SOUNDBLEND
                addAp += addAp * (10 * Skills.SkillTree.Check(sd, 5349)) / 100; // TR_STAGE_MANNER
                break;
            case >= 5358 and <= 5364: // TR_GEF_NOCTURN .. TR_PRON_MARCH
                if (sd.SkillState.SkillIdOld == 5350) // TR_RETROSPECTION
                {
                    addAp += addAp * 50 / 100;
                    sd.SkillState.SkillIdOld = s.Id; // prevents the bonus on a later cast without Retrospection
                }
                break;
            case Skills.WindhawkSkills.WH_CRESCIVE_BOLT:
                if (sd.Sc.Get(Skills.WindhawkSc.CresciveBolt) is { Val1: >= 3 }) addAp += 2;
                break;
            case 5446: // SH_HYUN_ROK_CANNON
                if (Skills.SkillTree.Check(sd, 5443) > 0 || sd.Sc.Has(ScTemporaryCommunion)) addAp += 1; // SH_COMMUNE_WITH_HYUN_ROK, SC_TEMPORARY_COMMUNION
                break;
        }
        Heal(sd, addAp);
    }

    /// <summary>skill_castend_pos's GiveAp (skill.cpp:5309-5323).</summary>
    public static void GiveApPos(Player sd, SkillData s, int lv)
    {
        var addAp = s.GiveAp[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1];
        if (addAp <= 0) return;
        if (s.Id is Skills.WindhawkSkills.WH_DEEPBLINDTRAP or Skills.WindhawkSkills.WH_SOLIDTRAP or Skills.WindhawkSkills.WH_SWIFTTRAP
                or Skills.WindhawkSkills.WH_FLAMETRAP && Skills.SkillTree.Check(sd, Skills.WindhawkSkills.WH_ADVANCED_TRAP) >= 3)
            addAp += 1;
        Heal(sd, addAp);
    }
}
