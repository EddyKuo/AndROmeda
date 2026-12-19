// Ported from rathena src/map/script.cpp:21702-21751 (BUILDIN_FUNC(instance_create)) (commit 1c33058), GPL-3.0.
// Without an owner argument the API takes the attached player's character/party/guild/clan id (owner 0).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_create("&lt;instance name&gt;"{,&lt;instance mode&gt;{,&lt;owner id&gt;}})</summary>
public sealed class Instance_create : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_create"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var mode = InstanceMode.Party;
        if (st.HasData(3))
        {
            var m = st.GetNum(3);
            if (m < (int)InstanceMode.None || m > (int)InstanceMode.Clan)
            {
                h.Log($"buildin_instance_create: Unknown instance mode {m} for '{name}'");
                return false;
            }
            mode = (InstanceMode)m;
        }
        var ownerId = 0;
        var subject = 0;
        if (st.HasData(4)) ownerId = st.GetNum(4);
        else if (mode == InstanceMode.None) ownerId = st.Oid;
        else
        {
            // If sd is nullptr, instance_create will return -2.
            if (!st.Vm.Rid2Sd(st, "buildin_instance_create")) { st.PushInt(-2); return true; }
            subject = st.Rid;
        }
        var r = h.Api!.Instance.Create(new CallContext(Caller.Npc(st.Oid), subject), name, mode, ownerId);
        if (r.Code == ResultCode.InvalidArgument && r.Value == -1) h.Log($"instance_create: Unknown instance {name} creation was attempted.");
        st.PushInt(r.Ok ? r.Value : r.Value != 0 ? r.Value : -2);
        return true;
    }
}
