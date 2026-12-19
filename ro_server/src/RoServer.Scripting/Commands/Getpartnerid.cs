// Ported from rathena src/map/script.cpp:14470-14484 (BUILDIN_FUNC(getpartnerid)) (commit 1c33058), GPL-3.0.
// The character's partner id comes from Game API Family.Get.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getpartnerid({&lt;char id&gt;}): the partner's character id, 0 for none.</summary>
public sealed class Getpartnerid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getpartnerid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getpartnerid", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Family.Get(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value!.PartnerId : 0);
        return true;
    }
}
