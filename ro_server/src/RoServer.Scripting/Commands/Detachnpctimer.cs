// Ported from rathena src/map/script.cpp:11920-11940 (BUILDIN_FUNC(detachnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>detachnpctimer {"&lt;NPC name&gt;"};</summary>
public sealed class Detachnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["detachnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var npcId = st.HasData(2) ? rt.FindNpc(st.GetLatin1(2)) : st.Oid;
        if (!rt.AttachNpcTimer(npcId, 0))
        {
            st.PushInt(1);
            rt.Log("detachnpctimer: Invalid NPC.");
            return false;
        }
        st.PushInt(0);
        return true;
    }
}
