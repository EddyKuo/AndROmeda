// Ported from rathena src/map/script.cpp:9303-9333 (BUILDIN_FUNC(getequipid)) (commit 1c33058), GPL-3.0.
// The worn items come from the item script host (IItemScriptHost.Item.EquipIdAt); NPC scripts read them through
// Game API Market.GetEquip (the same as getequipname).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequipid({&lt;equipment slot&gt;{,&lt;char_id&gt;}})</summary>
public sealed class Getequipid : IScriptCommand
{
    public const int EqiCompoundOn = -1, EqiMax = 21; // pc.hpp enum equip_index

    public IReadOnlyList<string> Names { get; } = ["getequipid"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getequipid", out var cid))
        {
            st.PushInt(-1);
            return false;
        }
        var num = st.GetOptNum(2, EqiCompoundOn);
        var item = (st.Vm.Host as IItemScriptHost)?.Item;
        if (num == EqiCompoundOn)
        {
            st.PushInt(item is { HasEquip: true } ? item.EquipItemId : -1);
            return true;
        }
        if (num < 0 || num >= EqiMax) // equip_index_check
        {
            st.Vm.Host.Log($"buildin_getequipid: Unknown equip index '{num}'");
            st.PushInt(-1);
            return false;
        }
        if (item is not null)
        {
            st.PushInt(item.EquipIdAt?.Invoke(num) ?? -1);
            return true;
        }
        st.PushInt(CommandApi.Api(st) is { } api && api.Market.GetEquip(CommandApi.Context(st, cid), num) is { Ok: true, Value: { } e }
            ? e.ItemId : -1);
        return true;
    }
}
