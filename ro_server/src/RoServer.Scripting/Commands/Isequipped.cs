// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(isequipped) 16777-16852,
// BUILDIN_FUNC(getequipcardid), BUILDIN_FUNC(getiteminfo) with ITEMINFO_* (script.hpp:2238-2258),
// BUILDIN_FUNC(mesitemlink) with ItemDatabase::create_item_link_for_mes (itemdb.cpp, PACKETVER >= 20151104 tags)
// and the feature.mesitemlink* battle settings (battle.cpp:8865-8867).
// These run in item scripts too (the subject is the item's player), so they use the host's Game API, not an NPC host.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>isequipped(&lt;id&gt;{,&lt;id&gt;{,...}})</summary>
public sealed class Isequipped : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["isequipped"];

    public bool Run(ScriptState st)
    {
        // If the player is not attached it is a script error anyway... but better prevent the map server from crashing...
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid) || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(0);
            return true;
        }
        var ids = new List<int>();
        for (var i = 2; st.HasData(i); i++) // FETCH (i+2, id) else id = 0
        {
            var id = st.GetNum(i);
            ids.Add(id);
            if (id == 0) break;
        }
        var r = api.Unit.IsEquipped(CommandApi.Context(st, st.Rid), ids);
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>getequipcardid(&lt;equipment slot&gt;,&lt;card slot&gt;)</summary>
public sealed class Getequipcardid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequipcardid"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "getequipcardid") || CommandApi.Api(st) is not { } api) return true;
        var r = api.Unit.EquipCard(CommandApi.Context(st, st.Rid), st.GetNum(2), st.GetNum(3));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>Item lookups by name (item_db.searchname: AegisName, then English name) or id.</summary>
internal static class ItemLookup
{
    /// <summary>The item at loc (a name or an id); 0 when the name or id is unknown.</summary>
    public static int IdArg(ScriptState st, IGameApi api, int loc, out string text)
    {
        var ctx = st.Vm.Host.Context(st);
        text = st.IsString(loc) ? CType.Latin1(st.GetStr(loc)) : st.GetNum(loc).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return api.Inventory.FindItem(ctx, text) is { Ok: true } r ? r.Value : 0;
    }
}

/// <summary>getiteminfo(&lt;item id&gt;|"&lt;item name&gt;",&lt;type&gt;)</summary>
public sealed class Getiteminfo : IScriptCommand
{
    private const int AegisNameInfo = 18; // ITEMINFO_AEGISNAME

    public IReadOnlyList<string> Names { get; } = ["getiteminfo"];

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(3);
        ItemDetail? d = null;
        if (CommandApi.Api(st) is { } api && ItemLookup.IdArg(st, api, 2, out _) is var id and > 0
            && api.Unit.ItemDetail(st.Vm.Host.Context(st), id) is { Ok: true, Value: { } v })
            d = v;
        if (d is null)
        {
            if (type != AegisNameInfo) st.PushInt(-1);
            else st.PushStr([]);
            return true;
        }
        const int ItWeapon = 5, ItArmor = 4, ItAmmo = 10; // item_types
        switch (type)
        {
            case 0: st.PushInt(d.Buy); break;
            case 1: st.PushInt(d.Sell); break;
            case 2: st.PushInt(d.Type); break;
            case 3: st.PushInt(d.MaxChance); break;
            case 4: st.PushInt(d.Gender); break;
            case 5: st.PushInt(d.Locations); break;
            case 6: st.PushInt(d.Weight); break;
            case 7: st.PushInt(d.Attack); break;
            case 8: st.PushInt(d.Defense); break;
            case 9: st.PushInt(d.Range); break;
            case 10: st.PushInt(d.Slots); break;
            case 11: st.PushInt(d.Type is ItWeapon or ItAmmo ? d.SubType : d.View); break; // keep old compatibility
            case 12: st.PushInt(d.EquipLevelMin); break;
            case 13: st.PushInt(d.Type == ItWeapon ? d.WeaponLevel : 0); break;
            case 14: st.PushInt(d.ViewId); break;
            case 15: st.PushInt(d.EquipLevelMax); break;
            case 16: st.PushInt(d.MagicAttack); break; // RENEWAL
            case 17: st.PushInt(d.Id); break;
            case AegisNameInfo: st.PushStr(Encoding.Latin1.GetBytes(d.AegisName)); break;
            case 19: st.PushInt(d.Type == ItArmor ? d.ArmorLevel : 0); break;
            case 20: st.PushInt(d.SubType); break;
            default: st.PushInt(-1); break;
        }
        return true;
    }
}

/// <summary>mesitemlink(&lt;item id&gt;|"&lt;item name&gt;"{,&lt;use brackets&gt;{,"&lt;display name&gt;"}})</summary>
public sealed class Mesitemlink : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mesitemlink"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) { st.PushConstStr([]); return true; }
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        var ctx = st.Vm.Host.Context(st);
        if (id <= 0 || api.Unit.ItemDetail(ctx, id) is not { Ok: true, Value: { } d })
        {
            st.Vm.Host.Log(st.IsString(2) ? $"buildin_mesitemlink: Item \"{text}\" does not exist." : $"buildin_mesitemlink: Item ID {text} does not exist.");
            st.PushConstStr([]);
            return false;
        }
        var useBrackets = !st.HasData(3) || st.GetNum(3) != 0;
        byte[]? name = st.HasData(4) ? st.GetStr(4) : null;
        int Flag(string n) => api.World.BattleFlag(ctx, n) is { Ok: true } r ? r.Value : -1;
        var link = Flag("feature.mesitemlink") is var f && (f == -1 ? 1 : f) != 0; // battle.cpp default 1
        var brackets = Flag("feature.mesitemlink_brackets") == 1;
        var dbname = Flag("feature.mesitemlink_dbname") == 1;
        var display = name is not null && !dbname ? name : Encoding.Latin1.GetBytes(d.Name); // forcefully overwritten, else ename
        if (!link)
        {
            st.PushStr(display);
            return true;
        }
        var s = new List<byte>();
        s.AddRange("<ITEM>"u8.ToArray()); // PACKETVER >= 20151104
        if (useBrackets || brackets) s.Add((byte)'[');
        s.AddRange(display);
        if (useBrackets || brackets) s.Add((byte)']');
        s.AddRange(Encoding.Latin1.GetBytes($"<INFO>{d.Id}</INFO></ITEM>"));
        st.PushStr(s.ToArray());
        return true;
    }
}
