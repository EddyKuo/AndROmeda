// Ported from rathena src/map/script.cpp:14437-14447 (BUILDIN_FUNC(divorce)) (commit 1c33058), GPL-3.0.
// pc_divorce goes through Game API Family.Divorce; the script waits for it (an offline partner is a database write).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>divorce({&lt;char id&gt;})</summary>
public sealed class Divorce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["divorce"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_divorce", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var task = h.Api!.Family.Divorce(new CallContext(Caller.Npc(st.Oid), cid));
        if (task.IsCompleted)
        {
            var ok = task.Result.Ok;
            st.PushInt(ok ? 1 : 0);
            return ok;
        }
        st.State = ScriptRunState.Stop;
        h.Await(st, task, r =>
        {
            st.PushInt(r.Ok ? 1 : 0);
            st.State = ScriptRunState.Run;
        });
        return true;
    }
}
