// Ported from rathena src/map/script.cpp:27391-27415 (BUILDIN_FUNC(item_enchant)) (commit 1c33058), GPL-3.0.
// The item_enchant_db check and clif_enchantwindow_open go through Game API ItemUi.OpenEnchant.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>item_enchant &lt;client lua index&gt;{,&lt;char id&gt;};</summary>
public sealed class Item_enchant : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["item_enchant"];

    public bool Run(ScriptState st)
    {
        const string func = "buildin_item_enchant";
        if (!st.Vm.CharId2Sd(st, 3, func, out var cid)) return false;
        var index = st.GetNum64(2);
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.ItemUi.OpenEnchant(CommandApi.Context(st, cid), index);
        switch (r.Code)
        {
            case ResultCode.Ok:
            case ResultCode.Overweight: // clif_enchantwindow_open showed MSI_ENCHANT_FAILED_OVER_WEIGHT; the command still succeeds
                return true;
            case ResultCode.NotFound:
                st.Vm.Host.Log($"{func}: {(ulong)index} is not a valid item enchant index.");
                return false;
            default:
                st.Vm.Host.Log($"{func}: {r.Code}");
                return false;
        }
    }
}
