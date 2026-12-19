// Ported from rathena src/map/script.cpp:25827-25857 (BUILDIN_FUNC(achievementadd)) (commit 1c33058), GPL-3.0.
// achievement_add goes through Game API Achievement.Add. Left out: the sd->state.pc_loaded check (a player is
// reachable by the API only once loaded).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementadd(&lt;achievement id&gt;{,&lt;char id&gt;})</summary>
public sealed class Achievementadd : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementadd"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_achievementadd", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Add(new CallContext(Caller.Npc(st.Oid), cid), id);
        if (r.Code == ResultCode.NotFound)
        {
            h.Log($"buildin_achievementadd: Achievement '{id}' doesn't exist.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(r.Ok ? 1 : 0);
        return true;
    }
}
