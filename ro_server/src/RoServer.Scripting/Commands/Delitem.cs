// Ported from rathena src/map/script.cpp:8569-8641 (BUILDIN_FUNC(delitem)) (commit 1c33058), GPL-3.0.
// buildin_delitem_search goes through Game API Inventory.Take, which takes the whole amount or nothing.
// Left out: cart, storage and guild storage variants; Take does not prefer ordinary (cardless, unrefined) stacks.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>delitem &lt;item id&gt;|"&lt;item name&gt;",&lt;amount&gt;{,&lt;account id&gt;};</summary>
public sealed class Delitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["delitem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 4);
        if (cid == 0)
        {
            // In any case cancel script execution
            st.State = ScriptRunState.End;
            return true;
        }
        var ctx = new CallContext(Caller.Npc(st.Oid), cid);
        int nameid;
        var arg = st.IsString(2) ? st.GetLatin1(2) : st.GetNum(2).ToString();
        if (h.Api!.Inventory.FindItem(ctx, arg) is not { Ok: true } f)
        {
            h.Log($"buildin_delitem: unknown item \"{arg}\".");
            st.State = ScriptRunState.End;
            return false;
        }
        nameid = f.Value;
        var amount = st.GetNum(3);
        if (amount <= 0) return true; // nothing to do

        if (h.Api.Inventory.Take(ctx, new ItemAmount(nameid, amount)).Ok) return true; // success

        h.Log($"buildin_delitem: failed to delete {amount} items (CID={cid} item_id={nameid}).");
        st.State = ScriptRunState.End;
        // st->mes_active = 0; clif_scriptclose(*sd, st->oid) (script.cpp:8646-8650): ZC_CLOSE_DIALOG, the close button
        if (h.Dialog(st) is { } d)
        {
            d.MesActive = false;
            NpcCommand.ScriptClose(h, d);
        }
        return false;
    }
}
