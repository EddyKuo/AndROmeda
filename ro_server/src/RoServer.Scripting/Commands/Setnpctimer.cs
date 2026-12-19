// Ported from rathena src/map/script.cpp:11868-11890 (BUILDIN_FUNC(setnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setnpctimer &lt;tick&gt;{,"&lt;NPC name&gt;"};</summary>
public sealed class Setnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var tick = st.GetNum(2);
        var npcId = st.HasData(3) ? rt.FindNpc(st.GetLatin1(3)) : st.Oid;
        if (!rt.SetNpcTimer(npcId, tick))
        {
            st.PushInt(1);
            rt.Log("setnpctimer: Invalid NPC.");
            return false;
        }
        st.PushInt(0);
        return true;
    }
}
