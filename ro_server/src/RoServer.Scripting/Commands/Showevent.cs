// Ported from rathena src/map/script.cpp:21165-21206 (BUILDIN_FUNC(showevent)) (commit 1c33058), GPL-3.0.
// clif_quest_show_event goes through Game API Quest.ShowEvent (the icon and colour checks are there).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>showevent &lt;icon&gt;{,&lt;mark color&gt;{,&lt;char_id&gt;}}</summary>
public sealed class Showevent : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["showevent"];

    private const int QMarkNone = 0, QMarkMax = 4; // script.hpp e_questinfo_markcolor

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_showevent", out var cid)) return false;
        var icon = st.GetNum(2);
        var color = QMarkNone;
        if (st.HasData(3))
        {
            color = st.GetNum(3);
            if (color < QMarkNone || color >= QMarkMax)
            {
                h.Log($"buildin_showevent: Invalid color '{color}', defaulting to QMARK_NONE.");
                color = QMarkNone;
            }
        }
        h.Api!.Quest.ShowEvent(new CallContext(Caller.Npc(st.Oid), cid), icon, color); // no NPC: nothing to show
        return true;
    }
}
