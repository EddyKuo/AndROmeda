// Ported from rathena src/map/script.cpp:7480-7553 (BUILDIN_FUNC(checkweight)) (commit 1c33058), GPL-3.0.
// The weight, pc_checkadditem (with the item_db Stack.Inventory limit) and free-slot checks are Game API
// Inventory.CheckWeight over the whole list.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>checkweight(&lt;item id&gt;|"&lt;item name&gt;",&lt;amount&gt;{,...}): 1 when the player can carry them all.</summary>
public sealed class Checkweight : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkweight"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_checkweight")) return true;
        var h = st.Vm.Host;
        var nbargs = st.LastData + 1;
        if (nbargs % 2 != 0)
        {
            h.Log("buildin_checkweight: Invalid nb of args should be a multiple of 2.");
            st.PushInt(0);
            return false;
        }
        var ctx = new CallContext(Caller.Npc(st.Oid), st.Rid);
        var items = new List<ItemAmount>();
        for (var i = 2; i < nbargs; i += 2)
        {
            var key = st.IsString(i) ? CType.Latin1(st.GetStr(i)) : st.GetNum(i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (h.Api?.Inventory.FindItem(ctx, key) is not { Ok: true } f)
            {
                h.Log($"buildin_checkweight: Invalid item '{CType.Latin1(st.GetStr(i))}'.");
                st.PushInt(0);
                return false;
            }
            var amount = (ushort)st.GetNum(i + 1);
            if (amount < 1)
            {
                h.Log($"buildin_checkweight: Invalid amount '{amount}'.");
                st.PushInt(0);
                return false;
            }
            items.Add(new ItemAmount(f.Value, amount));
        }
        st.PushInt(h.Api!.Inventory.CheckWeight(ctx, items) is { Ok: true, Value.Fits: true } ? 1 : 0);
        return true;
    }
}
