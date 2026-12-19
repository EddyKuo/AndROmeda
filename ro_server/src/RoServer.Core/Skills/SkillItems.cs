// Skills cast through items (itemskill). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/script.cpp:11043-11078 BUILDIN_FUNC(itemskill) (sd->skillitem / skillitemlv / keep_requirement);
//   src/map/clif.cpp clif_item_skill (ZC_AUTORUN_SKILL).
// The client answers ZC_AUTORUN_SKILL with CZ_USE_SKILL (or CZ_USE_SKILL_TOGROUND); UnitSkill.RequestId / RequestPos
// then cast it at the item's level without the canact check or the requirements, and skill_check_condition_castbegin
// takes the delay-consume item (UnitSkill.CheckCastBegin). Left out: Hocus-Pocus (abra_flag), pc_delinvincibletimer.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class SkillItems
{
    /// <summary>
    /// buildin_itemskill: remember the skill and level, tell the client to cast it. False when the skill is unknown
    /// (the buildin's "Invalid skill" error); a running cast makes it do nothing (still true, as rathena's buildin).
    /// </summary>
    public static bool Start(MapInstance map, Player p, int skillId, int lv, bool keepRequirement)
    {
        var data = map.Data!;
        if (data.Skills.Get(skillId) is not { } s) return false;
        if (p.Cast.Casting) return true; // sd->ud.skilltimer != INVALID_TIMER
        var st = p.SkillState;
        st.SkillItem = skillId;
        st.SkillItemLv = lv;
        st.SkillItemKeepRequirement = keepRequirement;
        AutoRun(p, data, s.Id, lv);
        return true;
    }

    /// <summary>clif_item_skill: ZC_AUTORUN_SKILL.</summary>
    public static void AutoRun(Player p, GameData data, int skillId, int lv)
    {
        var s = data.Skills.Get(skillId)!;
        var raw = System.Text.Encoding.ASCII.GetBytes(s.Name);
        p.Send(new ZcAutorunSkill
        {
            SkillId = (ushort)skillId, SkillType = (uint)s.Inf, SkillLv = (ushort)lv,
            SkillSp = (ushort)s.Require.Sp[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1],
            SkillRange = (ushort)SkillTree.Range2(p, s, lv, data), SkillName = raw.Length > 23 ? raw[..23] : raw, UpFlag = 0,
        });
    }
}
