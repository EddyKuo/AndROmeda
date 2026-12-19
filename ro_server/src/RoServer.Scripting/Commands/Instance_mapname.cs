// Ported from rathena src/map/script.cpp:21839-21858 (BUILDIN_FUNC(instance_mapname)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_mapname("&lt;map name&gt;"{,&lt;instance id&gt;})</summary>
public sealed class Instance_mapname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_mapname"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        var instanceId = st.HasData(3) ? st.GetNum(3) : InstanceIds.Of(st, h, InstanceMode.None);
        // Check that instance mapname is a valid map
        var r = instanceId > 0 ? h.Api!.Instance.MapName(new CallContext(Caller.Npc(st.Oid)), str, instanceId) : ResultCode.NotFound;
        st.PushConstStr(r is { Ok: true, Value: { } name } ? CType.Bytes(name) : []);
        return true;
    }
}
