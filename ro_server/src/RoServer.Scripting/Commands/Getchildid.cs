// Ported from rathena src/map/script.cpp:14486-14500 (BUILDIN_FUNC(getchildid)) (commit 1c33058), GPL-3.0.
// The character's child id comes from Game API Family.Get.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getchildid({&lt;char id&gt;}): the child's character id, 0 for none.</summary>
public sealed class Getchildid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getchildid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getchildid", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Family.Get(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value!.ChildId : 0);
        return true;
    }
}
