// Ported from rathena src/map/script.cpp:6038-6056 (BUILDIN_FUNC(itemheal)) (commit 1c33058), GPL-3.0.
// pc_itemheal is in Core (Items/ItemUse.cs) behind Status.ItemHeal; sd->itemid comes from the item script host.
// Left out: potion_flag 1 (the potion-pitcher skills store the values instead of healing; M6).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>itemheal &lt;hp&gt;,&lt;sp&gt;{,&lt;char_id&gt;};</summary>
public sealed class Itemheal : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["itemheal"];

    public bool Run(ScriptState st)
    {
        var hp = st.GetNum(2);
        var sp = st.GetNum(3);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_itemheal", out var charId)) return true;
        if (CommandApi.Api(st) is not { } api) return true;
        var itemId = (st.Vm.Host as IItemScriptHost)?.Item.ItemId ?? 0;
        var r = api.Status.ItemHeal(CommandApi.Context(st, charId), itemId, hp, sp);
        if (!r.Ok) st.Vm.Host.Log($"buildin_itemheal: {r.Code}");
        return true;
    }
}

