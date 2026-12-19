// Ported from rathena src/map/script.cpp:11043-11078 (BUILDIN_FUNC(itemskill)) (commit 1c33058), GPL-3.0.
// rathena stores sd->skillitem and sends clif_item_skill; the client then casts (Core Skills/SkillItems.cs through
// Skill.ItemSkill, which also does the skill name / id check and the skilltimer check).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>itemskill &lt;skill id&gt;|"&lt;skill name&gt;",&lt;level&gt;{,&lt;keep requirement&gt;};</summary>
public sealed class Itemskill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["itemskill"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_itemskill")) return true;
        var skill = st.IsString(2) ? st.GetLatin1(2) : st.GetNum(2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var lv = st.GetNum(3);
        if (CommandApi.Api(st) is not { } api) return true;
        var keep = st.HasData(4) && st.GetNum(4) != 0;
        var r = api.Skill.ItemSkill(st.Vm.Host.Context(st), skill, lv, keep);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_itemskill: Invalid skill {skill} passed to item bonus. Skipping.");
            return false; // SCRIPT_CMD_FAILURE
        }
        if (!r.Ok) st.Vm.Host.Log($"buildin_itemskill: {r.Code}");
        return true;
    }
}
