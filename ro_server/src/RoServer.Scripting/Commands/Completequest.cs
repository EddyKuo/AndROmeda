// Ported from rathena src/map/script.cpp:21095-21108 (BUILDIN_FUNC(completequest)) (commit 1c33058), GPL-3.0.
// quest_update_status(Q_COMPLETE) goes through Game API Quest.Complete; a missing quest is silently ignored.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>completequest &lt;ID&gt;{,&lt;char_id&gt;};</summary>
public sealed class Completequest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["completequest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_completequest", out var cid)) return false;
        h.Api!.Quest.Complete(new CallContext(Caller.Npc(st.Oid), cid), st.GetNum(2));
        return true;
    }
}
