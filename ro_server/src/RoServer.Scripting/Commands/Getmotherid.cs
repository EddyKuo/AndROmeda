// Ported from rathena src/map/script.cpp:14502-14516 (BUILDIN_FUNC(getmotherid)) (commit 1c33058), GPL-3.0.
// The character's mother id comes from Game API Family.Get.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getmotherid({&lt;char id&gt;}): the mother's character id, 0 for none.</summary>
public sealed class Getmotherid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmotherid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getmotherid", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Family.Get(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value!.MotherId : 0);
        return true;
    }
}
