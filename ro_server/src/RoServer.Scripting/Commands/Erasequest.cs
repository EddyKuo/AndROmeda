// Ported from rathena src/map/script.cpp:21076-21092 (BUILDIN_FUNC(erasequest)) (commit 1c33058), GPL-3.0.
// quest_delete goes through Game API Quest.Erase.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>erasequest &lt;ID&gt;{,&lt;char_id&gt;};</summary>
public sealed class Erasequest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["erasequest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_erasequest", out var cid)) return false;
        var questId = st.GetNum(2);
        if (!h.Api!.Quest.Erase(new CallContext(Caller.Npc(st.Oid), cid), questId).Ok)
            h.Log($"quest_delete: Character {cid} doesn't have quest {questId}.");
        return true;
    }
}
