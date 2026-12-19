// Ported from rathena src/map/script.cpp:12574-12629 (BUILDIN_FUNC(getstatus)) (commit 1c33058), GPL-3.0.
// The active status changes come from Game API Skill.GetStatuses (val1-4 and the time left, -1 without a timer).
// Left out: the SC_MAX upper bound (an unknown type simply is not active).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getstatus(&lt;effect type&gt;{,&lt;type&gt;{,&lt;char_id&gt;}})</summary>
public sealed class Getstatus : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getstatus"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getstatus", out var cid)) return false;
        var id = st.GetNum(2);
        var type = st.GetOptNum(3);
        if (id <= -1) // id <= SC_NONE
        {
            h.Log($"script.cpp:getstatus: Invalid status type given ({id}).");
            return true;
        }
        var list = h.Api!.Skill.GetStatuses(UnitCommand.For(st, cid));
        var sce = list.Ok ? list.Value!.FirstOrDefault(s => s.Type == id) : null;
        if (sce is null) // Check if the status is active
        {
            st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case 1: st.PushInt(sce.Val1); break;
            case 2: st.PushInt(sce.Val2); break;
            case 3: st.PushInt(sce.Val3); break;
            case 4: st.PushInt(sce.Val4); break;
            case 5: st.PushInt(sce.RemainingMs < 0 ? -1 : (int)Math.Min(sce.RemainingMs, int.MaxValue)); break; // the amount of time remaining
            default: st.PushInt(1); break;
        }
        return true;
    }
}
