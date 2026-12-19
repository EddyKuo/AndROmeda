// Ported from rathena src/map/script.cpp:8915-8942 (BUILDIN_FUNC(getnpcid)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getnpcid(&lt;type&gt;{,"&lt;npc name&gt;"})</summary>
public sealed class Getnpcid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getnpcid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var num = st.GetNum(2);
        var npcId = st.Oid;
        if (st.HasData(3))
        {
            // unique npc name
            npcId = NpcCommand.NpcByName(st, h, st.GetLatin1(3));
            if (npcId == 0)
            {
                st.PushInt(0); // Npc not found.
                return true;
            }
        }
        if (num == 0) st.PushInt(npcId);
        else
        {
            h.Log($"buildin_getnpcid: invalid parameter ({num}).");
            st.PushInt(0);
        }
        return true;
    }
}
