// Ported from rathena src/map/script.cpp:25951-25979 (BUILDIN_FUNC(achievementexists)) (commit 1c33058), GPL-3.0.
// The completed check goes through Game API Achievement.Exists. Left out: the sd->state.pc_loaded check.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementexists(&lt;achievement id&gt;{,&lt;char id&gt;}): true when the player completed it.</summary>
public sealed class Achievementexists : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementexists"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_achievementexists", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Exists(new CallContext(Caller.Npc(st.Oid), cid), id);
        if (r.Code == ResultCode.NotFound) h.Log($"buildin_achievementexists: Achievement '{id}' doesn't exist.");
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
