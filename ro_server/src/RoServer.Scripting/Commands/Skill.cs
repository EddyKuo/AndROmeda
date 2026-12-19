// Ported from rathena src/map/script.cpp:10372-10392 (BUILDIN_FUNC(skill)) and src/map/pc.cpp:5453-5464 pc_skill
// ADDSKILL_PERMANENT (commit 1c33058), GPL-3.0.
// ADDSKILL_PERMANENT (0, SKILL_PERM) and ADDSKILL_PERMANENT_GRANTED (3, SKILL_PERM_GRANT) set the learned level through
// Skill.SetSkill; quest skills such as TF_THROWSTONE (npc/quests/skills/thief_skills.txt:347) are learned this way.
// ADDSKILL_TEMP (1) and ADDSKILL_TEMP_ADDLEVEL (2), the equipment bonus skills (pc.cpp:5466-5486), go to
// Skill.AddTemporarySkill while status_calc_pc runs the equipment's script; outside it they are only logged.
// Left out: the granted flag of 3 is not kept apart.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>skill &lt;skill id&gt;|"&lt;skill name&gt;",&lt;level&gt;{,&lt;flag&gt;}; and addtoskill</summary>
public sealed class Skill : IScriptCommand
{
    private const int AddskillPermanent = 0, AddskillTemp = 1, AddskillTempAddLevel = 2, AddskillPermanentGranted = 3; // pc.hpp:1484-1487

    public IReadOnlyList<string> Names { get; } = ["skill", "addtoskill"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_skill")) return true; // no player attached
        var id = st.IsString(2) ? st.GetLatin1(2) : st.GetNum(2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var level = st.GetNum(3);
        var flag = st.HasData(4) ? st.GetNum(4) : st.FuncName == "addtoskill" ? 2 : 1; // ADDSKILL_TEMP(_ADDLEVEL)
        if (flag is AddskillPermanent or AddskillPermanentGranted && CommandApi.Api(st) is { } api)
        {
            var ctx = st.Vm.Host.Context(st);
            var skillId = api.Unit.SkillId(ctx, id) is { Ok: true } r ? r.Value : 0;
            if (skillId <= 0) { st.Vm.Host.Log($"{st.FuncName}: skill {id} does not exist in the skill database"); return true; }
            var set = api.Skill.SetSkill(ctx, skillId, level);
            if (!set.Ok) st.Vm.Host.Log($"{st.FuncName} {id},{level},{flag}: {set.Code}");
            return true;
        }
        if (flag is AddskillTemp or AddskillTempAddLevel && CommandApi.Api(st) is { } tapi)
        {
            var ctx = st.Vm.Host.Context(st);
            var skillId = tapi.Unit.SkillId(ctx, id) is { Ok: true } r ? r.Value : 0;
            if (skillId <= 0) { st.Vm.Host.Log($"{st.FuncName}: skill {id} does not exist in the skill database"); return true; }
            // granted only while status_calc_pc runs the equipment's script; elsewhere it would be dropped by the next one
            if (tapi.Skill.AddTemporarySkill(ctx, skillId, level, flag == AddskillTempAddLevel) is { Ok: false } t)
                st.Vm.Host.Log($"{st.FuncName} {id},{level},{flag}: temporary skill not granted ({t.Code})");
            return true;
        }
        st.Vm.Host.Log($"{st.FuncName} {id},{level},{flag}: unknown flag");
        return true;
    }
}
