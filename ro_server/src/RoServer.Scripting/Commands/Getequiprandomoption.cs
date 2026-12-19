// Ported from rathena src/map/script.cpp:24867-24909 (BUILDIN_FUNC(getequiprandomoption)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequiprandomoption(&lt;equipment slot&gt;,&lt;index&gt;,&lt;type&gt;{,&lt;char id&gt;})</summary>
public sealed class Getequiprandomoption : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequiprandomoption"];

    public bool Run(ScriptState st)
    {
        var pos = st.GetNum(2);
        var index = st.GetNum(3);
        var type = st.GetNum(4);
        if (!st.Vm.CharId2Sd(st, 5, "buildin_getequiprandomoption", out var rid))
        {
            st.PushInt(-1);
            return false;
        }
        if (index is < 0 or >= 5)
        {
            st.Vm.Host.Log($"buildin_getequiprandomoption: Invalid random option index {index}.");
            st.PushInt(-1);
            return false;
        }
        if (CommandApi.Api(st) is not { } api) { st.PushInt(-1); return false; }
        var r = api.ItemUi.GetEquipOptions(CommandApi.Context(st, rid), pos);
        if (r is not { Ok: true, Value: { } slots })
        {
            st.Vm.Host.Log($"buildin_getequiprandomoption: No item equipped at pos {pos} (CID={rid}).");
            st.PushInt(-1);
            return false;
        }
        var o = slots[index];
        int val;
        switch (type)
        {
            case Getrandomoptinfo.RoaId: val = o.Id; break;
            case Getrandomoptinfo.RoaValue: val = o.Value; break;
            case Getrandomoptinfo.RoaParam: val = o.Param; break;
            default:
                st.Vm.Host.Log($"buildin_getequiprandomoption: Invalid attribute type {type} (Max 5).");
                val = 0;
                break;
        }
        st.PushInt(val);
        return true;
    }
}
