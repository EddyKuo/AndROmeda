// Ported from rathena src/map/script.cpp:27334-27389 (BUILDIN_FUNC(item_reform)) (commit 1c33058), GPL-3.0.
// The used-item and item_reform_db checks run in Game API ItemUi.OpenReform (itemId 0 = the used item).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>item_reform {&lt;item id&gt;|"&lt;item name&gt;"{,&lt;char id&gt;}};</summary>
public sealed class Item_reform : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["item_reform"];

    public bool Run(ScriptState st)
    {
        const string func = "buildin_item_reform";
        if (!st.Vm.CharId2Sd(st, 3, func, out var cid)) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        var ctx = CommandApi.Context(st, cid);
        if (ItemUiCommand.ItemArg(st, api, ctx, 2, func) is not { } itemId) return false;
        var r = api.ItemUi.OpenReform(ctx, itemId);
        switch (r.Code)
        {
            case ResultCode.Ok: return true;
            case ResultCode.InvalidArgument: st.Vm.Host.Log($"{func}: Called outside of an item script without item id, or from an item that is not a DelayConsume type."); return false;
            case ResultCode.NotFound: st.Vm.Host.Log($"{func}: Item ID {itemId} is not in the Item Reform database."); return false;
            default: st.Vm.Host.Log($"{func}: {r.Code}"); return false;
        }
    }
}
