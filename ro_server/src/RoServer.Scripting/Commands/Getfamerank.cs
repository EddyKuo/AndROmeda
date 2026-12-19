// Ported from rathena src/map/script.cpp:27521-27530 (BUILDIN_FUNC(getfamerank)) (commit 1c33058), GPL-3.0.
// pc_famerank goes through Game API Player.FameRank (Core/Social/FameLists.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getfamerank({&lt;char id&gt;}): the place 1..10 in the fame list of the player's class, 0 when not listed.</summary>
public sealed class Getfamerank : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getfamerank"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getfamerank", out var cid)) return false;
        var r = h.Api!.Player.FameRank(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}
