// Ported from rathena src/map/script.cpp:11823-11864 (BUILDIN_FUNC(getnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getnpctimer(&lt;type of information&gt;{,"&lt;NPC name&gt;"})</summary>
public sealed class Getnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var type = st.GetNum(2);
        var npcId = st.HasData(3) ? rt.FindNpc(st.GetLatin1(3)) : st.Oid;
        if (rt.GetNpcTimer(npcId, type) is not { } val)
        {
            st.PushInt(0);
            rt.Log("getnpctimer: Invalid NPC.");
            return false;
        }
        st.PushInt(unchecked((int)val));
        return true;
    }
}
