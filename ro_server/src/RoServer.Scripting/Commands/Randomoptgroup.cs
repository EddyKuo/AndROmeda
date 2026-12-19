// Ported from rathena src/map/script.cpp:27031-27053 (BUILDIN_FUNC(randomoptgroup), setd_sub_num of .@opt_id,
// .@opt_value, .@opt_param) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>randomoptgroup(&lt;random option group ID&gt;)</summary>
public sealed class Randomoptgroup : IScriptCommand
{
    private static readonly byte[] IdVar = CType.Bytes(".@opt_id"), ValueVar = CType.Bytes(".@opt_value"), ParamVar = CType.Bytes(".@opt_param");

    public IReadOnlyList<string> Names { get; } = ["randomoptgroup"];

    public bool Run(ScriptState st)
    {
        var id = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.ItemUi.RollGroup(st.Vm.Host.Context(st), id);
        if (r is not { Ok: true, Value: { } slots })
        {
            st.Vm.Host.Log($"buildin_randomoptgroup: Invalid random option group id ({id})!");
            return false;
        }
        var str = st.Vm.Env.Str;
        int idId = str.Add(IdVar), valueId = str.Add(ValueVar), paramId = str.Add(ParamVar);
        for (var i = 0; i < slots.Count; i++)
        {
            st.Vm.SetRegNum(st, 0, RegDb.Uid(idId, (uint)i), IdVar, slots[i].Id, null);
            st.Vm.SetRegNum(st, 0, RegDb.Uid(valueId, (uint)i), ValueVar, slots[i].Value, null);
            st.Vm.SetRegNum(st, 0, RegDb.Uid(paramId, (uint)i), ParamVar, slots[i].Param, null);
        }
        return true;
    }
}
