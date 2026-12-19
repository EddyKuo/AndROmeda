// Ported from rathena src/map/script.cpp:8165-8344 (BUILDIN_FUNC(makeitem), BUILDIN_FUNC(makeitem2))
// (commit 1c33058), GPL-3.0. The item rules by type and map_addflooritem are the server's (Units/ScriptUnits.cs).
// Left out: makeitem3 / makeitem4 (random options, enchant grade).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// makeitem &lt;item id&gt;|"&lt;item name&gt;",&lt;amount&gt;,"&lt;map name&gt;",&lt;X&gt;,&lt;Y&gt;{,&lt;canShowEffect&gt;};
/// makeitem2 ...,&lt;identify&gt;,&lt;refine&gt;,&lt;attribute&gt;,&lt;card1&gt;,&lt;card2&gt;,&lt;card3&gt;,&lt;card4&gt;{,&lt;canShowEffect&gt;};
/// </summary>
public sealed class Makeitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["makeitem", "makeitem2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var func = st.FuncName;
        var two = func == "makeitem2";
        var ctx = NpcCommand.Ctx(st);
        int nameid;
        var appraise = false;
        if (st.IsString(2))
        {
            var name = st.GetLatin1(2);
            nameid = h.Api!.Inventory.FindItem(ctx, name) is { Ok: true } r ? r.Value : 0;
            if (nameid == 0)
            {
                h.Log($"buildin_{func}: Unknown item {name}");
                return false;
            }
        }
        else
        {
            var val = st.GetNum(2);
            if (!two && val < 0)
            {
                appraise = true; // flag = 1
                val = -val;
            }
            nameid = val;
            if (!h.Api!.Inventory.ItemInfo(ctx, nameid).Ok)
            {
                h.Log($"buildin_{func}: Unknown item id {(uint)nameid}");
                return false;
            }
        }
        var amount = two ? st.GetNum(3) : (ushort)st.GetNum(3);
        var mapname = st.GetLatin1(4);
        var x = st.GetNum(5);
        var y = st.GetNum(6);
        if (mapname == "this" && !st.Vm.Rid2Sd(st, "buildin_" + func)) return true; // Failed...
        ItemDetails? details = null;
        var canShowEffect = false;
        if (two)
        {
            details = new ItemDetails(st.GetNum(7), st.GetNum(8), st.GetNum(9), st.GetNum(10), st.GetNum(11), st.GetNum(12), st.GetNum(13));
            if (st.HasData(14) && st.GetNum(14) != 0) canShowEffect = true;
        }
        else if (st.HasData(7)) canShowEffect = st.GetNum(7) != 0;
        h.Api!.Unit.MakeItem(ctx, new FloorItemSpec(nameid, amount, mapname, x, y, canShowEffect) { AppraiseByType = appraise, Details = details });
        return true;
    }
}
