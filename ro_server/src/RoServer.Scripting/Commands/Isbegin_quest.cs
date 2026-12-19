// Ported from rathena src/map/script.cpp:21149-21162 (BUILDIN_FUNC(isbegin_quest)) (commit 1c33058), GPL-3.0.
// quest_check(HAVEQUEST) through Game API Quest.State; returns 0 not started, 1 active, 2 complete.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>isbegin_quest(&lt;ID&gt;{,&lt;char_id&gt;})</summary>
public sealed class Isbegin_quest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["isbegin_quest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_isbegin_quest", out var cid)) return false;
        var r = h.Api!.Quest.State(new CallContext(Caller.Npc(st.Oid), cid), st.GetNum(2), QuestCheckType.HaveQuest);
        var i = r.Ok ? r.Value : -1;
        st.PushInt(i + (i < 1 ? 1 : 0));
        return true;
    }
}
