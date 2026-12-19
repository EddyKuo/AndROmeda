// Ported from rathena src/map/script.cpp:21650-21698 (script_instancegetid) and 21864-21879
// (BUILDIN_FUNC(instance_id)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_id({&lt;instance mode&gt;})</summary>
public sealed class Instance_id : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_id"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mode = InstanceMode.None; // Default to the attached NPC
        if (st.HasData(2))
        {
            var m = st.GetNum(2);
            if (m <= (int)InstanceMode.None || m > (int)InstanceMode.Clan)
            {
                h.Log($"buildin_instance_id: Unknown instance mode {m}.");
                st.PushInt(0);
                return true;
            }
            mode = (InstanceMode)m;
        }
        st.PushInt(InstanceIds.Of(st, h, mode));
        return true;
    }
}

/// <summary>script_instancegetid for the instance_* adapters.</summary>
public static class InstanceIds
{
    /// <summary>IM_NONE: the instance of the NPC (st-&gt;oid); otherwise the attached player's character/party/guild/clan instance.</summary>
    public static int Of(ScriptState st, INpcScriptHost h, InstanceMode mode)
    {
        var api = h.Api!.Instance;
        if (mode == InstanceMode.None)
        {
            var r = api.OfNpc(new CallContext(Caller.Npc(st.Oid)), st.Oid);
            return r.Ok ? r.Value : 0;
        }
        if (st.Rid == 0) return 0; // map_id2sd(st->rid) is null
        var s = api.OfSubject(new CallContext(Caller.Npc(st.Oid), st.Rid), mode);
        return s.Ok ? s.Value : 0;
    }
}
