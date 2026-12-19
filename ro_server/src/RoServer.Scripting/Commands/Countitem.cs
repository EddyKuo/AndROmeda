// Ported from rathena src/map/script.cpp:7224-7258 (BUILDIN_FUNC(countitem)) (commit 1c33058), GPL-3.0.
// script_countitem_sub goes through Game API Inventory.Count. Left out: countitem2/3/4.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>countitem(&lt;item id&gt;|"&lt;item name&gt;"{,&lt;account ID&gt;})</summary>
public sealed class Countitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["countitem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 3);
        if (cid == 0)
        {
            st.PushInt(0);
            return false;
        }
        var ctx = new CallContext(Caller.Npc(st.Oid), cid);
        var arg = st.IsString(2) ? st.GetLatin1(2) : st.GetNum(2).ToString(); // item name / item id
        if (h.Api!.Inventory.FindItem(ctx, arg) is not { Ok: true } f)
        {
            h.Log($"buildin_countitem: Invalid item '{arg}'.");
            st.PushInt(0);
            return false;
        }
        var count = h.Api.Inventory.Count(ctx, f.Value);
        st.PushInt(count.Ok ? count.Value : 0);
        return true;
    }
}
