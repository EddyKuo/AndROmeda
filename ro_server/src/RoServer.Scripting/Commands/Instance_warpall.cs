// Ported from rathena src/map/script.cpp:21885-21976 (buildin_instance_warpall_sub, BUILDIN_FUNC(instance_warpall))
// (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_warpall "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;instance id&gt;{,&lt;flag&gt;}};</summary>
public sealed class Instance_warpall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_warpall"];

    /// <summary>IWA_NOTDEAD (script.hpp:2214).</summary>
    private const int IwaNotDead = 0x01;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapn = st.GetLatin1(2);
        var instanceId = st.HasData(5) ? st.GetNum(5) : InstanceIds.Of(st, h, InstanceMode.Party);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var flag = st.GetOptNum(6);
        var r = instanceId > 0
            ? h.Api!.Instance.WarpAll(new CallContext(Caller.Npc(st.Oid)), mapn, x, y, instanceId, (flag & IwaNotDead) != 0)
            : ResultCode.NotFound;
        if (!r.Ok)
        {
            h.Log($"buildin_instance_warpall: Instance map for instance ID {instanceId} is not found.");
            return false;
        }
        return true;
    }
}
