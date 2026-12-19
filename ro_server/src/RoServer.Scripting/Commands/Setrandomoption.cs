// Ported from rathena src/map/script.cpp:24916-24963 (BUILDIN_FUNC(setrandomoption)) (commit 1c33058), GPL-3.0.
// The item change (unequip, set, resend, equip) is ItemUi.SetEquipOption (Core Items/RandomOptions.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>setrandomoption(&lt;equipment slot&gt;,&lt;index&gt;,&lt;id&gt;,&lt;value&gt;,&lt;param&gt;{,&lt;char id&gt;})</summary>
public sealed class Setrandomoption : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setrandomoption"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 7, "buildin_setrandomoption", out var rid)) return false;
        var pos = st.GetNum(2);
        var index = st.GetNum(3);
        var id = st.GetNum(4);
        var value = st.GetNum(5);
        var param = st.GetNum(6);
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return false; }
        var r = api.ItemUi.SetEquipOption(CommandApi.Context(st, rid), pos, index, new RandomOptionValue(id, value, param));
        switch (r.Code)
        {
            case ResultCode.Ok:
                st.PushInt(1);
                return true;
            case ResultCode.InvalidArgument:
                st.Vm.Host.Log($"buildin_setrandomoption: Invalid random option index {index}.");
                break;
            case ResultCode.NotFound when api.ItemUi.GetEquipOptions(CommandApi.Context(st, rid), pos).Ok:
                st.Vm.Host.Log($"buildin_setrandomoption: Random option ID {id} does not exists.");
                break;
            default:
                st.Vm.Host.Log($"buildin_setrandomoption: No item equipped at pos {pos} (CID={rid}).");
                break;
        }
        st.PushInt(0);
        return false;
    }
}
