// Ported from rathena src/map/script.cpp:25981-26029 (BUILDIN_FUNC(achievementupdate)) (commit 1c33058), GPL-3.0.
// Setting a counter, the complete date or the reward date goes through Game API Achievement.Update.
// Left out: the sd->state.pc_loaded check.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementupdate(&lt;achievement id&gt;,&lt;type&gt;,&lt;value&gt;{,&lt;char id&gt;})</summary>
public sealed class Achievementupdate : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementupdate"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        int id = st.GetNum(2), type = st.GetNum(3), value = st.GetNum(4);
        if (!st.Vm.CharId2Sd(st, 5, "buildin_achievementupdate", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Update(new CallContext(Caller.Npc(st.Oid), cid), id, type, value);
        switch (r.Code)
        {
            case ResultCode.NotFound:
                h.Log($"buildin_achievementupdate: Achievement '{id}' doesn't exist.");
                st.PushInt(0);
                return false;
            case ResultCode.InvalidArgument:
                h.Log($"buildin_achievementupdate: Unknown type '{type}'.");
                st.PushInt(0);
                return false;
        }
        st.PushInt(r.Ok ? 1 : 0);
        return true;
    }
}
