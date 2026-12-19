// Ported from rathena src/map/script.cpp:25890-25917 (BUILDIN_FUNC(achievementinfo)) (commit 1c33058), GPL-3.0.
// achievement_check_progress goes through Game API Achievement.Info. Left out: the sd->state.pc_loaded check.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementinfo(&lt;achievement id&gt;,&lt;type&gt;{,&lt;char id&gt;})</summary>
public sealed class Achievementinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_achievementinfo", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Info(new CallContext(Caller.Npc(st.Oid), cid), id, st.GetNum(3));
        if (r.Code == ResultCode.NotFound)
        {
            h.Log($"buildin_achievementinfo: Achievement '{id}' doesn't exist.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}
