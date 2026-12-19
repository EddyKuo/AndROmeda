// Ported from rathena src/map/script.cpp:21111-21127 (BUILDIN_FUNC(changequest)) (commit 1c33058), GPL-3.0.
// quest_change goes through Game API Quest.Change.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>changequest &lt;ID&gt;,&lt;ID2&gt;{,&lt;char_id&gt;};</summary>
public sealed class Changequest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["changequest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_changequest", out var cid)) return false;
        int from = st.GetNum(2), to = st.GetNum(3);
        var r = h.Api!.Quest.Change(new CallContext(Caller.Npc(st.Oid), cid), from, to);
        if (!r.Ok)
            h.Log(r.Code == ResultCode.NotFound
                ? $"quest_change: quest {to} not found in DB."
                : $"quest_change: Character {cid} can't change quest {from} to {to}.");
        return true;
    }
}
