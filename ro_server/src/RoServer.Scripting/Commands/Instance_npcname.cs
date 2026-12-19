// Ported from rathena src/map/script.cpp:21809-21833 (BUILDIN_FUNC(instance_npcname)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_npcname("&lt;npc name&gt;"{,&lt;instance id&gt;})</summary>
public sealed class Instance_npcname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_npcname"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        var instanceId = st.HasData(3) ? st.GetNum(3) : InstanceIds.Of(st, h, InstanceMode.None);
        var r = instanceId > 0 ? h.Api!.Instance.NpcName(new CallContext(Caller.Npc(st.Oid)), str, instanceId) : ResultCode.NotFound;
        if (r is { Ok: true, Value: { } name })
        {
            st.PushConstStr(CType.Bytes(name));
            return true;
        }
        h.Log($"buildin_instance_npcname: Invalid instance NPC (instance_id: {instanceId}, NPC name: \"{str}\".)");
        st.State = ScriptRunState.End;
        return false;
    }
}
