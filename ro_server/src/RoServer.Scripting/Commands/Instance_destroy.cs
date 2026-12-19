// Ported from rathena src/map/script.cpp:21757-21775 (BUILDIN_FUNC(instance_destroy)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_destroy {&lt;instance id&gt;};</summary>
public sealed class Instance_destroy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_destroy"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var instanceId = st.HasData(2) ? st.GetNum(2) : InstanceIds.Of(st, h, InstanceMode.None);
        if (instanceId == 0)
        {
            h.Log($"buildin_instance_destroy: Trying to destroy invalid instance {instanceId}.");
            return false;
        }
        h.Api!.Instance.Destroy(new CallContext(Caller.Npc(st.Oid), st.Rid), instanceId);
        return true;
    }
}
