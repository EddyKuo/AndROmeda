// Ported from rathena src/map/script.cpp:21041-21055 (BUILDIN_FUNC(questinfo_refresh)) (commit 1c33058), GPL-3.0.
// pc_show_questinfo goes through Game API Quest.Refresh (Core/Quests/QuestInfo.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>questinfo_refresh {&lt;char_id&gt;};</summary>
public sealed class Questinfo_refresh : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["questinfo_refresh"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_questinfo_refresh", out var cid)) return false;
        h.Api!.Quest.Refresh(new CallContext(Caller.Npc(st.Oid), cid));
        return true;
    }
}
