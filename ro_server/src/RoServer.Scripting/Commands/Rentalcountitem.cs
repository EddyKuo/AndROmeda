// Ported from rathena src/map/script.cpp:7427-7471 (BUILDIN_FUNC(rentalcountitem)) and script_countitem_sub
// (the non-expanded rental branch) (commit 1c33058), GPL-3.0.
// Left out: rentalcountitem2 / 3 / 4 (refine, cards, random options).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>rentalcountitem(&lt;item id&gt;|"&lt;item name&gt;"{,&lt;account ID&gt;})</summary>
public sealed class Rentalcountitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["rentalcountitem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.AccountArg(st, h, 3); // script_accid2sd(3)
        if (cid == 0) return false;
        var itemId = UnitCommand.ItemArg(st, h, 2, out var text);
        if (itemId == 0)
        {
            h.Log($"buildin_rentalcountitem: Invalid item '{text}'.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(h.Api!.Unit.CountRental(UnitCommand.For(st, cid), itemId) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
