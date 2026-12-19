// Ported from rathena src/map/script.cpp:20948-21039 (BUILDIN_FUNC(questinfo)) (commit 1c33058), GPL-3.0.
// The icon and colour checks and the NPC's entry list are in Game API Quest.Info (Core/Quests/QuestInfo.cs).
// Left out: rathena compiles the condition here (parse_script) and ends the script when it does not parse; here the
// condition is compiled when it is first checked (Achievements' condition runner logs a script that does not parse).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>questinfo &lt;Icon&gt;{,&lt;Map Mark Color&gt;{,&lt;condition&gt;}};</summary>
public sealed class Questinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["questinfo"];

    private const int QMarkNone = 0, QMarkMax = 4; // script.hpp e_questinfo_markcolor

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var icon = st.GetNum(2);
        var color = QMarkNone;
        if (st.HasData(3))
        {
            color = st.GetNum(3);
            if (color < QMarkNone || color >= QMarkMax)
            {
                h.Log($"buildin_questinfo: invalid color '{color}', defaulting to QMARK_NONE.");
                color = QMarkNone;
            }
        }
        string? condition = st.GetOptLatin1(4);
        var r = h.Api!.Quest.Info(new CallContext(Caller.Npc(st.Oid)), icon, color, condition);
        if (r.Code == ResultCode.NotFound)
        {
            h.Log("buildin_questinfo: No NPC attached.");
            return false;
        }
        return true;
    }
}
