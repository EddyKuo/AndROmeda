// Ported from rathena src/map/script.cpp:10421-10432 (BUILDIN_FUNC(getskilllv)) (commit 1c33058), GPL-3.0.
// pc_checkskill comes from the item script host; NPC scripts read the player's level through Game API Unit.CheckSkill.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getskilllv(&lt;skill id&gt;|"&lt;skill name&gt;")</summary>
public sealed class Getskilllv : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getskilllv"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_getskilllv")) return true; // no player attached
        var skill = st.IsString(2) ? st.GetLatin1(2) : st.GetNum(2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (st.Vm.Host is IItemScriptHost item)
        {
            st.PushInt(item.Item.SkillLevel?.Invoke(skill) ?? 0);
            return true;
        }
        var level = CommandApi.Api(st) is { } api && api.Unit.CheckSkill(st.Vm.Host.Context(st), skill) is { Ok: true } r ? r.Value : 0;
        st.PushInt(level);
        return true;
    }
}
