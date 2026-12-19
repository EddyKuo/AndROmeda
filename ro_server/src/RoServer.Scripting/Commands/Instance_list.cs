// Ported from rathena src/map/script.cpp:22351-22382 (BUILDIN_FUNC(instance_list), setd_sub_num of
// '.@instance_list') (commit 1c33058), GPL-3.0.
// rathena refuses the map with id 0 (its "doesn't exist" check compares with 0); an unknown map gives 0 here as there.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_list("&lt;map name&gt;"{,&lt;instance mode&gt;})</summary>
public sealed class Instance_list : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_list"];

    private static readonly byte[] VarName = CType.Bytes(".@instance_list");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = st.GetLatin1(2);
        InstanceMode? mode = null; // IM_MAX: any
        if (st.HasData(3))
        {
            var m = st.GetNum(3);
            if (m < (int)InstanceMode.None || m > (int)InstanceMode.Clan)
            {
                h.Log($"buildin_instance_list: Unknown instance mode {m} for '{map}'");
                return false;
            }
            mode = (InstanceMode)m;
        }
        var r = h.Api!.Instance.List(new CallContext(Caller.Npc(st.Oid)), map, mode);
        var ids = r is { Ok: true, Value: { } v } ? v : [];
        var id = st.Vm.Env.Str.Add(VarName);
        for (var j = 0; j < ids.Count; j++)
            st.Vm.SetRegNum(st, 0, RegDb.Uid(id, (uint)j), VarName, ids[j], null);
        st.PushInt(ids.Count);
        return true;
    }
}
