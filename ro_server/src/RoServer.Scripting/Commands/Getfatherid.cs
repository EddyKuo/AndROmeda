// Ported from rathena src/map/script.cpp:14518-14532 (BUILDIN_FUNC(getfatherid)) (commit 1c33058), GPL-3.0.
// The character's father id comes from Game API Family.Get.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getfatherid({&lt;char id&gt;}): the father's character id, 0 for none.</summary>
public sealed class Getfatherid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getfatherid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getfatherid", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Family.Get(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value!.FatherId : 0);
        return true;
    }
}
