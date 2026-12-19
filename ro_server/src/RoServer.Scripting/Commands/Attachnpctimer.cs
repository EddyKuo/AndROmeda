// Ported from rathena src/map/script.cpp:11894-11916 (BUILDIN_FUNC(attachnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>attachnpctimer {"&lt;character name&gt;"};</summary>
public sealed class Attachnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["attachnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        if (rt.Npc(st.Oid) is null)
        {
            st.PushInt(1);
            rt.Log("setnpctimer: Invalid NPC.");
            return false;
        }
        var cid = NpcCommand.Nick2Sd(st, rt, 2);
        if (cid == 0)
        {
            st.PushInt(1);
            rt.Log("attachnpctimer: Invalid player.");
            return false;
        }
        rt.AttachNpcTimer(st.Oid, cid);
        st.PushInt(0);
        return true;
    }
}
