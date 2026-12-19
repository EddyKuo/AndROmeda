// Ported from rathena src/map/script.cpp:21783-21802 (BUILDIN_FUNC(instance_enter)) (commit 1c33058), GPL-3.0.
// The warp (pc_setpos) runs after the current map job, as Movement.Warp does.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_enter("&lt;instance name&gt;",{&lt;x&gt;,&lt;y&gt;,&lt;char_id&gt;,&lt;instance id&gt;})</summary>
public sealed class Instance_enter : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_enter"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var x = st.GetOptNum(3, -1);
        var y = st.GetOptNum(4, -1);
        var instanceId = st.HasData(6) ? st.GetNum(6) : InstanceIds.Of(st, h, InstanceMode.Party);
        if (!st.Vm.CharId2Sd(st, 5, "buildin_instance_enter", out var rid)) return false;
        var ctx = rid == st.Rid ? h.Context(st) : new CallContext(Caller.Npc(st.Oid), rid);
        var r = h.Api!.Instance.Enter(ctx, st.GetLatin1(2), x, y, instanceId);
        st.PushInt((int)(r.Ok ? r.Value : InstanceEnterResult.Other));
        return true;
    }
}
