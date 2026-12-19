// Ported from rathena src/map/script.cpp:25919-25949 (BUILDIN_FUNC(achievementcomplete)) (commit 1c33058), GPL-3.0.
// achievement_add (when missing) + achievement_update_achievement(complete) go through Game API Achievement.Complete.
// Left out: the sd->state.pc_loaded check.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>achievementcomplete(&lt;achievement id&gt;{,&lt;char id&gt;})</summary>
public sealed class Achievementcomplete : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievementcomplete"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var id = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_achievementcomplete", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Achievement.Complete(new CallContext(Caller.Npc(st.Oid), cid), id);
        if (r.Code == ResultCode.NotFound)
        {
            h.Log($"buildin_achievementcomplete: Achievement '{id}' doesn't exist.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(1);
        return true;
    }
}
