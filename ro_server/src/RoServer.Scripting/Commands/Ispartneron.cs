// Ported from rathena src/map/script.cpp:14452-14465 (BUILDIN_FUNC(ispartneron)) (commit 1c33058), GPL-3.0.
// pc_ismarried + map_charid2sd(partner) come from Game API Family.Get.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>ispartneron({&lt;char id&gt;}): 1 when the player is married and the partner is online.</summary>
public sealed class Ispartneron : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["ispartneron"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_ispartneron", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Family.Get(new CallContext(Caller.Npc(st.Oid), cid));
        if (r is not { Ok: true, Value: { PartnerId: > 0, PartnerOnline: true } })
        {
            st.PushInt(0);
            return false;
        }
        st.PushInt(1);
        return true;
    }
}
