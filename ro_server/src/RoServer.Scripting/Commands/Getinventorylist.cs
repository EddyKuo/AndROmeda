// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(getinventorylist) 15029-15070,
// BUILDIN_FUNC(countitem) 7224-7267 for countitem2 (expanded 1) with script_countitem_sub 7137-7202,
// BUILDIN_FUNC(delitem2) 8669-8778 (exact_match 1 of buildin_delitem_search) and BUILDIN_FUNC(countinarray) 6751-6851.
// The item matching is the Unit group's (Core/Units/ScriptUnits.Misc.cs).
// Left out: countitem3/4, delitem3/4 and the storage / guild storage / cart variants of delitem2 (no NPC uses them).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getinventorylist {&lt;char_id&gt;}: the @inventorylist_* arrays and @inventorylist_count.</summary>
public sealed class Getinventorylist : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getinventorylist"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getinventorylist", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var rows = api.Unit.InventoryList(CommandApi.Context(st, cid)) is { Ok: true, Value: { } v } ? v : [];
        var vm = st.Vm;
        void Set(string name, int j, long value)
        {
            var bytes = Encoding.Latin1.GetBytes(name);
            vm.SetRegNum(st, cid, RegDb.Uid(vm.Env.Str.Add(name), (uint)j), bytes, value, null); // pc_setreg
        }
        var j = 0;
        foreach (var it in rows)
        {
            Set("@inventorylist_id", j, it.ItemId);
            Set("@inventorylist_idx", j, it.Index);
            Set("@inventorylist_amount", j, it.Amount);
            Set("@inventorylist_equip", j, it.Equip);
            Set("@inventorylist_refine", j, it.Refine);
            Set("@inventorylist_identify", j, it.Identify ? 1 : 0);
            Set("@inventorylist_attribute", j, it.Attribute);
            for (var k = 0; k < 4; k++) Set($"@inventorylist_card{k + 1}", j, k < it.Cards.Count ? it.Cards[k] : 0); // MAX_SLOTS
            Set("@inventorylist_expire", j, it.Expire);
            Set("@inventorylist_bound", j, it.Bound);
            Set("@inventorylist_enchantgrade", j, it.EnchantGrade);
            for (var k = 0; k < 5; k++) // MAX_ITEM_RDM_OPT
            {
                var o = k < it.Options.Count ? it.Options[k] : new RandomOptionValue(0, 0, 0);
                Set($"@inventorylist_option_id{k + 1}", j, o.Id);
                Set($"@inventorylist_option_value{k + 1}", j, o.Value);
                Set($"@inventorylist_option_parameter{k + 1}", j, o.Param);
            }
            Set("@inventorylist_tradable", j, it.Tradable ? 1 : 0);
            Set("@inventorylist_favorite", j, it.Favorite ? 1 : 0);
            j++;
        }
        Set("@inventorylist_count", 0, j);
        return true;
    }
}

/// <summary>countitem2(&lt;item id&gt;,&lt;identify&gt;,&lt;refine&gt;,&lt;attribute&gt;,&lt;card1&gt;,&lt;card2&gt;,&lt;card3&gt;,&lt;card4&gt;{,&lt;account ID&gt;})</summary>
public sealed class Countitem2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["countitem2"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) { st.PushInt(0); return true; }
        var cid = AccountArgs.CharOf(st, api, 10); // script_accid2sd
        if (cid == 0) return false;
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        var details = new ItemDetails(st.GetNum(3), st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7), st.GetNum(8), st.GetNum(9));
        var r = id > 0 ? api.Unit.CountItemExact(CommandApi.Context(st, cid), id, details) : ResultCode.NotFound;
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_countitem2: Invalid item '{text}'.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>delitem2 &lt;item id&gt;,&lt;amount&gt;,&lt;identify&gt;,&lt;refine&gt;,&lt;attribute&gt;,&lt;card1&gt;,&lt;card2&gt;,&lt;card3&gt;,&lt;card4&gt;{,&lt;account ID&gt;}</summary>
public sealed class Delitem2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["delitem2"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return true;
        var cid = AccountArgs.CharOf(st, api, 11); // script_accid2sd
        if (cid == 0)
        {
            st.State = ScriptRunState.End; // In any case cancel script execution
            return true;
        }
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        if (id <= 0 || api.Unit.ItemDetail(st.Vm.Host.Context(st), id) is not { Ok: true })
        {
            st.Vm.Fail(st, $"buildin_delitem2: unknown item \"{text}\".");
            return false;
        }
        var amount = st.GetNum(3);
        var details = new ItemDetails(st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7), st.GetNum(8), st.GetNum(9), st.GetNum(10));
        if (amount <= 0) return true; // nothing to do
        var ctx = CommandApi.Context(st, cid);
        if (api.Unit.DeleteItemExact(ctx, id, amount, details).Ok) return true; // success
        st.Vm.Fail(st, $"buildin_delitem2: failed to delete {amount} items (AID={cid} item_id={id}).");
        if (NpcCommand.Host(st) is { } h && NpcCommand.Dialog(st, h) is { } d) NpcCommand.ScriptClose(h, d); // clif_scriptclose
        return false;
    }
}

/// <summary>countinarray &lt;array name&gt;[&lt;start index&gt;],&lt;array name&gt;[&lt;start index&gt;]</summary>
public sealed class Countinarray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["countinarray"];

    public bool Run(ScriptState st)
    {
        var data1 = st.GetData(2);
        var data2 = st.GetData(3);
        if (!data1.IsReference || !data2.IsReference)
        {
            st.Vm.Fail(st, "buildin_countinarray: not a variable");
            return false;
        }
        var name1 = st.RefName(data1);
        var name2 = st.RefName(data2);
        RegDb? ref1 = data1.Ref, ref2 = data2.Ref;
        if (Arrays.NeedsPlayer(name1) && Arrays.NeedsPlayer(name2) && !st.Vm.Rid2Sd(st, "buildin_countinarray")) return false;
        bool str1 = ScriptVm.IsStringVariable(name1), str2 = ScriptVm.IsStringVariable(name2);
        var size1 = st.Vm.StoreOf(st, name1, ref1)?.HighestKey(data1.RefId, str1) ?? 0;
        var size2 = st.Vm.StoreOf(st, name2, ref2)?.HighestKey(data2.RefId, str2) ?? 0;
        if (size1 == 0 || size2 == 0)
        {
            st.PushInt(0);
            return true;
        }
        if (size1 >= Arrays.MaxSize || size2 >= Arrays.MaxSize)
        {
            st.Vm.Fail(st, "buildin_countinarray: The array is too large.");
            return false;
        }
        var start1 = (uint)((ulong)data1.Num >> 32);
        var start2 = (uint)((ulong)data2.Num >> 32);
        if (start1 > size1 - 1 || start2 > size2 - 1)
        { // To prevent unintended behavior
            st.Vm.Fail(st, "buildin_countinarray: The given index of the array is higher than the array size.");
            return false;
        }
        int id1 = data1.RefId, id2 = data2.RefId;
        var count = 0;
        if (str1 && str2)
        {
            for (var i = start1; i < size1; i++)
            {
                var a = st.Vm.GetVal2Str(st, RegDb.Uid(id1, i), ref1);
                for (var j = start2; j < size2; j++)
                    if (a.AsSpan().SequenceEqual(st.Vm.GetVal2Str(st, RegDb.Uid(id2, j), ref2))) count++;
            }
        }
        else if (!str1 && !str2)
        {
            for (var i = start1; i < size1; i++)
            {
                var a = st.Vm.GetVal2Num(st, RegDb.Uid(id1, i), ref1);
                for (var j = start2; j < size2; j++)
                    if (a == st.Vm.GetVal2Num(st, RegDb.Uid(id2, j), ref2)) count++;
            }
        }
        else
        {
            st.Vm.Fail(st, "buildin_countinarray: Arrays do not match , You can't compare an int32 array to a string array.");
            return false;
        }
        st.PushInt(count);
        return true;
    }
}
