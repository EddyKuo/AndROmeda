// Sniper skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/archer/skill_factory_archer.cpp:293-300 (SN_SIGHT as StatusSkillImpl, SkillFalconAssault,
//   SkillFocusedArrowStrike, SkillWindWalker); archer/falconassault.cpp, focusedarrowstrike.cpp (RENEWAL branch),
//   windwalker.cpp;
//   src/map/status.cpp: SC_TRUESIGHT start 11630-11633 and its STR..LUK +5 (6771-6772, 6842-6843, 6915-6916,
//   6976-6977, 7056-7057, 7127-7128), critical 7513-7514, hit 7551-7552; SC_WINDWALK start 11347-11349, flee 7635-7636,
//   speed 8151-8152;
//   src/map/battle.cpp: SC_TRUESIGHT in battle_get_atkpercent 4370-4371, the SN_SHARPSHOOTING critical bonus 3080-3085
//   (RENEWAL +300), HT_BLITZBEAT / SN_FALCONASSAULT damage 6374-6396 (already in Battle/MiscAttack.cs).
// Coverage (Sniper, job 4012):
//   SN_SIGHT           done (SC_TRUESIGHT: +5 all stats, CRI +10*lv, HIT +3*lv, ATK +2*lv %)
//   SN_FALCONASSAULT   done (misc attack, damage in MiscAttack; the falcon is a skill_db requirement)
//   SN_SHARPSHOOTING   done (RENEWAL splash on the target, ratio 300+300*lv with the level modifier, +300 crit;
//                            the hit ends SC_CAMOUFLAGE; the monster formula keeps miscflag 2)
//   SN_WINDWALK        done (party members in the splash area, SC_WINDWALK: FLEE (lv+1)/2, speed haste 2*lv)
// Left out: the pre-renewal map_foreachindir path of SN_SHARPSHOOTING; battle_calc_base_damage dropping BDMG_CRIT for
// non-players using it (battle.cpp:4173-4174).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>The Sniper sc_type values (status.hpp).</summary>
public static class SniperSc
{
    public const int TrueSight = 120, WindWalk = 121;
}

public static class SniperSkills
{
    public const int SN_SIGHT = 380, SN_FALCONASSAULT = 381, SN_SHARPSHOOTING = 382, SN_WINDWALK = 383;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(SN_SIGHT));
        add(new FalconAssault());
        add(new FocusedArrowStrike());
        add(new WindWalker());
    }

    public sealed class FalconAssault() : SkillImpl(SN_FALCONASSAULT)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
    }

    public sealed class FocusedArrowStrike() : SplashSkillImpl(SN_SHARPSHOOTING)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Type == BlType.Mob)
            {
                if ((mflag & 2) != 0) ratio += -100 + 140 * lv; // splash damage bonus
                else ratio += 100 + 50 * lv;
                return;
            }
            ratio += -100 + 300 + 300 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if ((flag & 1) != 0) StatusChange.End(map, src, RangerSc.Camouflage);
        }
    }

    public sealed class WindWalker() : SkillImpl(SN_WINDWALK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                UnitSkill.NoDamage(map, target, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, SniperSc.WindWalk, 100, lv, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            PriestSkills.ForEachPartyMember(map, sd, range,
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>is_attack_critical: SN_SHARPSHOOTING adds 300 (RENEWAL, battle.cpp:3080-3085).</summary>
    public static int CriticalBonus(int skillId) => skillId is SN_SHARPSHOOTING or MercenarySkills.MA_SHARPSHOOTING ? 300 : 0;

    /// <summary>status_change_start's val setup for SC_TRUESIGHT and SC_WINDWALK. True when handled.</summary>
    public static bool StartValues(int type, int val1, ref int val2, ref int val3)
    {
        switch (type)
        {
            case SniperSc.TrueSight: // status.cpp:11630-11633
                val2 = 10 * val1; // critical increase
                val3 = 3 * val1; // hit increase
                return true;
            case SniperSc.WindWalk: // status.cpp:11347-11349
                val2 = (val1 + 1) / 2; // flee bonus is 1/1/2/2/3/3/4/4/5/5
                return true;
        }
        return false;
    }

    /// <summary>SC_TRUESIGHT's +5 to every stat (status_calc_str..luk).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (!sc.Has(SniperSc.TrueSight)) return;
        s.Str += 5; s.Agi += 5; s.Vit += 5; s.Int += 5; s.Dex += 5; s.Luk += 5;
    }

    /// <summary>status_calc_hit / status_calc_flee: SC_TRUESIGHT's val3 and SC_WINDWALK's val2.</summary>
    public static void HitFlee(StatusChanges sc, StatusData s)
    {
        if (sc.Get(SniperSc.TrueSight) is { } ts) s.Hit += ts.Val3;
        if (sc.Get(SniperSc.WindWalk) is { } ww) s.Flee += ww.Val2;
    }

    /// <summary>status_calc_critical: SC_TRUESIGHT's val2.</summary>
    public static int Critical(StatusChanges sc) => sc.Get(SniperSc.TrueSight)?.Val2 ?? 0;

    /// <summary>status_calc_speed's haste: SC_WINDWALK 2 * lv.</summary>
    public static int Haste(StatusChanges sc) => sc.Get(SniperSc.WindWalk) is { } ww ? 2 * ww.Val1 : 0;

    /// <summary>battle_get_atkpercent: SC_TRUESIGHT 2 * lv.</summary>
    public static int AtkPercent(StatusChanges sc) => sc.Get(SniperSc.TrueSight) is { } ts ? 2 * ts.Val1 : 0;
}
