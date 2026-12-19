// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(getitem2) (getitem2 / getitembound2),
// BUILDIN_FUNC(rentitem) and BUILDIN_FUNC(rentitem2), with script_accid2sd / script_mapid2sd for the account argument.
// The item rules (type, pet egg, pc_additem) are the Unit group's GiveItem (Core/Units/ScriptUnits.Player.cs).
// Left out: getitem3/4, getitembound3/4 and rentitem3/4 (random option arrays, enchant grade).
// These run in item scripts too, so they use the host's Game API, not an NPC host.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

internal static class AccountArgs
{
    /// <summary>script_accid2sd / script_mapid2sd: the char id of the account at loc, else the attached player; 0 for none.</summary>
    public static int CharOf(ScriptState st, IGameApi api, int loc)
    {
        if (!st.HasData(loc)) return st.Vm.Rid2Sd(st, "buildin_" + st.FuncName) ? st.Rid : 0;
        var aid = st.GetNum(loc);
        var ctx = st.Vm.Host.Context(st);
        if (api.Player.Online(ctx) is { Ok: true, Value: { } online })
            foreach (var cid in online)
                if (api.Player.Get(ctx, cid) is { Ok: true, Value: { } p } && p.AccountId == aid) return cid;
        st.Vm.Host.Log($"buildin_{st.FuncName}: Player with account id '{aid}' is not found.");
        return 0;
    }
}

/// <summary>
/// getitem2 &lt;item id&gt;,&lt;amount&gt;,&lt;identify&gt;,&lt;refine&gt;,&lt;attribute&gt;,&lt;card1&gt;,&lt;card2&gt;,&lt;card3&gt;,&lt;card4&gt;{,&lt;account ID&gt;}
/// and getitembound2 with &lt;bound type&gt; before the account id.
/// </summary>
public sealed class Getitem2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getitem2", "getitembound2"];

    public bool Run(ScriptState st)
    {
        var bound = 0;
        var aidPos = 11;
        if (st.FuncName == "getitembound2")
        {
            aidPos = 12;
            bound = st.GetNum(11);
            if (bound is < 0 or > 4) // BOUND_NONE .. BOUND_MAX
            {
                st.Vm.Host.Log($"script_getitembound2: Not a correct bound type! Type={bound}");
                return false;
            }
        }
        if (CommandApi.Api(st) is not { } api) return false;
        var cid = AccountArgs.CharOf(st, api, aidPos);
        if (cid == 0) return true; // no target
        var conv = st.IsString(2) ? "conv_str" : "conv_num";
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        if (id <= 0)
        {
            st.Vm.Host.Log($"buildin_getitem2: Nonexistant item {text} requested (by {conv}).");
            return false; // No item created.
        }
        var details = new ItemDetails(st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7), st.GetNum(8), st.GetNum(9), st.GetNum(10));
        var r = api.Unit.GiveItem(CommandApi.Context(st, cid), new ItemGrant(id, st.GetNum(3), details, bound));
        if (r.Ok) return true;
        st.Vm.Host.Log(r.Code == ResultCode.NotFound
            ? $"buildin_getitem2: Nonexistant item {text} requested (by {conv})."
            : "buildin_getitem2: Failed to add the item to player.");
        return false;
    }
}

/// <summary>
/// rentitem &lt;item id&gt;,&lt;seconds&gt;{,&lt;account_id&gt;} and
/// rentitem2 &lt;item id&gt;,&lt;time&gt;,&lt;identify&gt;,&lt;refine&gt;,&lt;attribute&gt;,&lt;card1&gt;,&lt;card2&gt;,&lt;card3&gt;,&lt;card4&gt;{,&lt;account_id&gt;}
/// </summary>
public sealed class Rentitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["rentitem", "rentitem2"];

    public bool Run(ScriptState st)
    {
        var two = st.FuncName == "rentitem2";
        if (CommandApi.Api(st) is not { } api) return false;
        var cid = AccountArgs.CharOf(st, api, two ? 11 : 4);
        if (cid == 0) return false;
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        if (id <= 0)
        {
            st.Vm.Host.Log($"buildin_{st.FuncName}: Nonexistant item {text} requested.");
            return false;
        }
        var details = two
            ? new ItemDetails(st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7), st.GetNum(8), st.GetNum(9), st.GetNum(10))
            : null;
        var r = api.Unit.GiveItem(CommandApi.Context(st, cid), new ItemGrant(id, 1, details, 0, st.GetNum(3)));
        if (r.Code == ResultCode.NotFound) st.Vm.Host.Log($"buildin_{st.FuncName}: Nonexistant item {text} requested.");
        return r.Ok;
    }
}
