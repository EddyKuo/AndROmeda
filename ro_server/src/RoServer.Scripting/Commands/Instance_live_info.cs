// Ported from rathena src/map/script.cpp:22299-22345 (BUILDIN_FUNC(instance_live_info)) and script.hpp:752-756
// (e_instance_live_info_type) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_live_info(&lt;info type&gt;{,&lt;instance id&gt;})</summary>
public sealed class Instance_live_info : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_live_info"];

    private const int IliName = 0, IliMode = 1, IliOwner = 2;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var type = st.GetNum(2);
        if (type < IliName || type > IliOwner)
        {
            h.Log($"buildin_instance_live_info: Unknown instance information type \"{type}\".");
            st.PushInt(-1);
            return false;
        }
        var id = st.HasData(3) ? st.GetNum(3) : InstanceIds.Of(st, h, InstanceMode.None);
        var r = id is > 0 and < int.MaxValue ? h.Api!.Instance.LiveInfo(new CallContext(Caller.Npc(st.Oid)), id) : ResultCode.NotFound;
        if (r is not { Ok: true, Value: { } im })
        {
            if (type == IliName) st.PushConstStr([]);
            else st.PushInt(-1);
            return true;
        }
        switch (type)
        {
            case IliName: st.PushStr(CType.Bytes(im.Name)); break;
            case IliMode: st.PushInt((int)im.Mode); break;
            case IliOwner: st.PushInt(im.OwnerId); break;
        }
        return true;
    }
}
