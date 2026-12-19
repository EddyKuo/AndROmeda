// Ported from rathena src/map/script.cpp:7656-7735 (BUILDIN_FUNC(getitem)) (commit 1c33058), GPL-3.0.
// pc_additem goes through Game API Inventory.Give: a stackable item in one call, other items one by one
// until one fails (rathena script.cpp:7721-7744).
// The item_db Stack.Inventory limit is checked inside pc_additem (InventoryOps.Add).
// Left out: getitembound, pet eggs (pet_create_egg).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getitem &lt;item id&gt;|"&lt;item name&gt;",&lt;amount&gt;{,&lt;account ID&gt;};</summary>
public sealed class Getitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getitem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var ctx = new CallContext(Caller.Npc(st.Oid));
        int nameid;
        if (st.IsString(2))
        {
            // "<item name>"
            var name = st.GetLatin1(2);
            if (h.Api!.Inventory.FindItem(ctx, name) is not { Ok: true } f)
            {
                h.Log($"buildin_getitem: Nonexistant item {name} requested.");
                return false; // No item created.
            }
            nameid = f.Value;
        }
        else
        {
            // <item id>
            nameid = st.GetNum(2);
            if (h.Api!.Inventory.FindItem(ctx, nameid.ToString()) is not { Ok: true })
            {
                h.Log($"buildin_getitem: Nonexistant item {nameid} requested.");
                return false; // No item created.
            }
        }
        // <amount>
        var amount = st.GetNum(3);
        if (amount <= 0) return true; // return if amount <=0, skip the useles iteration

        var cid = NpcCommand.AccountArg(st, h, 4);
        if (cid == 0) return true; // no target
        // Check if it's stackable.
        var stackable = h.Api.Inventory.ItemInfo(ctx, nameid) is not { Ok: true, Value: { Stackable: false } };
        var getCount = stackable ? amount : 1;
        var give = new CallContext(Caller.Npc(st.Oid), cid);
        for (var i = 0; i < amount; i += getCount)
        {
            var r = h.Api.Inventory.Give(give, new ItemAmount(nameid, getCount));
            if (!r.Ok)
            {
                h.Log($"buildin_getitem: Failed to add the item to player ({r.Code}).");
                return false;
            }
        }
        return true;
    }
}
