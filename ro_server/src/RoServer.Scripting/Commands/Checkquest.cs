// Ported from rathena src/map/script.cpp:21130-21146 (BUILDIN_FUNC(checkquest)) (commit 1c33058), GPL-3.0.
// quest_check goes through Game API Quest.State: -1 when the quest is not in the log.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>checkquest(&lt;ID&gt;{,PLAYTIME|HUNTING{,&lt;char_id&gt;}})</summary>
public sealed class Checkquest : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkquest"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var type = st.HasData(3) ? st.GetNum(3) : (int)QuestCheckType.HaveQuest;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_checkquest", out var cid)) return false;
        var r = h.Api!.Quest.State(new CallContext(Caller.Npc(st.Oid), cid), st.GetNum(2), (QuestCheckType)type);
        if (!r.Ok) h.Log($"quest_check_quest: Unknown parameter {type}");
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}
