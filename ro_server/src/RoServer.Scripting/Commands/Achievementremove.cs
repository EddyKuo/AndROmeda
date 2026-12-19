// Ported from rathena src/map/script.cpp:25859-25888 (BUILDIN_FUNC(achievementremove)) (commit 1c33058), GPL-3.0.
// achievement_remove goes through Game API Achievement.Remove. Left out: the sd->state.pc_loaded check.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementremove(&lt;achievement id&gt;{,&lt;char id&gt;})</summary>
public sealed class Achievementremove : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementremove"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_achievementremove", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Remove(new CallContext(Caller.Npc(st.Oid), cid), id);
        if (r.Code == ResultCode.NotFound)
        {
            h.Log($"buildin_achievementremove: Achievement '{id}' doesn't exist.");
            st.PushInt(0);
            return true; // rathena returns SCRIPT_CMD_SUCCESS here
        }
        st.PushInt(r.Ok ? 1 : 0);
        return true;
    }
}
