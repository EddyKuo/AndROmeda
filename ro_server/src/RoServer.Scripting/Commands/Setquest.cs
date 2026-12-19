// Ported from rathena src/map/script.cpp:21053-21071 (BUILDIN_FUNC(setquest)) (commit 1c33058), GPL-3.0.
// quest_add goes through Game API Quest.Set, which also calls pc_show_questinfo.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setquest &lt;ID&gt;{,&lt;char_id&gt;};</summary>
public sealed class Setquest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setquest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var questId = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_setquest", out var cid)) return false;
        var r = h.Api!.Quest.Set(new CallContext(Caller.Npc(st.Oid), cid), questId);
        if (!r.Ok)
            h.Log(r.Code == ResultCode.NotFound
                ? $"quest_add: quest {questId} not found in DB."
                : $"quest_add: Character {cid} already has quest {questId}.");
        return true;
    }
}
