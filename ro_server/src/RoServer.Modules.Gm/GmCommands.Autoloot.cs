// @autoloot, @autolootitem (@alootid) and @autoloottype (@aloottype). Ported from rathena src/map/atcommand.cpp:6986-7224
// ACMD_FUNC(autoloot), ACMD_FUNC(autolootitem), ACMD_FUNC(autoloottype) and src/map/itemdb.cpp:3174-3191 itemdb_typename
// (commit 1c33058), GPL-3.0. The settings and the looting are Core/Items/AutoLoot.cs, reached through the Game API.
//
// Difference on purpose: @aloottype takes the type names. rathena tests "strncmp(name, ...) == 0 || atoi(message) == N"
// type by type, healing (0) first, so every name that is not a number already matches healing through atoi == 0
// ("@aloottype +card" adds healing); here the names are tried first, then the numbers (426-rathena-diff.md §7.2).
using System.Globalization;
using System.Text.RegularExpressions;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>AUTOLOOTITEM_SIZE (config/core.hpp:15).</summary>
    private const int AutolootItemSize = 10;

    /// <summary>IT_MAX (mmo.hpp:238): the type bits @aloottype lists.</summary>
    private const int ItemTypeMax = 19;

    // Ported from rathena src/map/atcommand.cpp:6986-7012 (commit 1c33058), GPL-3.0
    /// <summary>@autoloot [rate %]: no value turns it off when on, else on at 100 %; the rate is kept in 0..100 %.</summary>
    private Result Autoloot(CallContext ctx, string message)
    {
        int rate;
        if (message.Length == 0)
        {
            var cur = api.Unit.GetAutoloot(ctx);
            if (!cur.Ok) return Failed(new(cur.Code));
            rate = cur.Value!.Rate != 0 ? 0 : 10000;
        }
        else
        {
            var drate = Atof(message);
            rate = double.IsNaN(drate) ? 0 : (int)Math.Clamp(drate * 100, int.MinValue, int.MaxValue); // (int32)(drate*100)
        }
        rate = Math.Clamp(rate, 0, 10000);
        var r = api.Unit.SetAutolootRate(ctx, rate);
        if (!r.Ok) return Failed(r);
        return rate != 0
            ? new(true, F(1187, rate / 100.0)) // Autolooting items with drop rates of %0.02f%% and below.
            : new(true, M(1188)); // Autoloot is now off.
    }

    /// <summary>atof: the longest leading decimal number (blanks, sign, digits, a point, an exponent); 0 when there is none.</summary>
    private static double Atof(string s)
    {
        var m = Regex.Match(s, @"^[ \t\n\r\f\v]*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)");
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>@alootid / @aloottype: "+x" adds (1), "-x" removes (2), "reset" clears (4), anything else is the help (3).</summary>
    private static (int Action, string Text) LootAction(string message)
    {
        if (message.Length == 0) return (3, message);
        if (message[0] == '+') return (1, message[1..]);
        if (message[0] == '-') return (2, message[1..]);
        return message == "reset" ? (4, message) : (3, message);
    }

    // Ported from rathena src/map/atcommand.cpp:7018-7117 (commit 1c33058), GPL-3.0
    private Result AutolootItem(CallContext ctx, string message)
    {
        var (action, rest) = LootAction(message);
        var itemId = 0;
        if (action < 3) // add or remove
        {
            // item_db.find(strtoul(message, nullptr, 10)), then item_db.searchname(message)
            var digits = Regex.Match(rest, @"^[ \t\n\r\f\v]*\+?(\d+)");
            if (digits.Success && uint.TryParse(digits.Groups[1].Value, out var id) && api.Inventory.ItemInfo(ctx, (int)id).Ok) itemId = (int)id;
            else if (api.Inventory.FindItem(ctx, rest) is { Ok: true } found) itemId = found.Value;
            if (itemId == 0) return new(false, M(1189)); // Item not found.
        }
        switch (action)
        {
            case 1:
            {
                var r = api.Unit.ChangeAutolootItem(ctx, itemId, add: true);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value switch
                {
                    AutolootChange.Already => new(false, M(1190)), // You're already autolooting this item.
                    AutolootChange.Full => new(false, M(1191)), // Your autolootitem list is full. ...
                    _ => new(true, ItemLine(ctx, 1192, itemId)), // Autolooting item: '%s'/'%s' {%u}
                };
            }
            case 2:
            {
                var r = api.Unit.ChangeAutolootItem(ctx, itemId, add: false);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value == AutolootChange.NotListed
                    ? new(false, M(1193)) // You're currently not autolooting this item.
                    : new(true, ItemLine(ctx, 1194, itemId)); // Removed item: '%s'/'%s' {%u} from your autolootitem list.
            }
            case 4:
            {
                var r = api.Unit.ResetAutoloot(ctx, items: true);
                return r.Ok ? new(true, M(1200)) : Failed(r); // Your autolootitem list has been reset.
            }
            default:
            {
                var cur = api.Unit.GetAutoloot(ctx);
                if (!cur.Ok) return Failed(new(cur.Code));
                var lines = new List<string>
                {
                    F(1195, AutolootItemSize), // You can have %d items on your autolootitem list.
                    M(1196), // To add an item to the list, use "@alootid +<item name or ID>". ...
                    M(1197), // "@alootid reset" will clear your autolootitem list.
                };
                if (cur.Value!.Items.Count == 0) lines.Add(M(1198)); // Your autolootitem list is empty.
                else
                {
                    lines.Add(M(1199)); // Items on your autolootitem list:
                    foreach (var id in cur.Value.Items)
                        if (ItemFormat(ctx, "'%s'/'%s' {%u}", id) is { } line) lines.Add(line);
                }
                return new(true, string.Join('\n', lines));
            }
        }
    }

    /// <summary>sprintf(msg_txt(id), item_data->name, item_db.create_item_link(item_data), item_data->nameid).</summary>
    private string ItemLine(CallContext ctx, int msgId, int itemId) => ItemFormat(ctx, M(msgId), itemId) ?? "";

    private static string? ItemFormatOf(string format, string aegis, string link, int id) =>
        Core.Data.MsgTable.CFormat(format, aegis, link, id);

    private string? ItemFormat(CallContext ctx, string format, int itemId)
    {
        if (api.Inventory.ItemInfo(ctx, itemId) is not { Ok: true, Value: { } info }) return null; // ShowDebug("Non-existant item ...")
        var link = api.Inventory.ItemLink(ctx, itemId) is { Ok: true, Value: { } l } ? l : "";
        return ItemFormatOf(format, info.AegisName, link, itemId);
    }

    /// <summary>itemdb_typename (itemdb.cpp:3174-3191).</summary>
    private static string ItemTypeName(int type) => type switch
    {
        0 => "Potion/Food", 2 => "Usable", 3 => "Etc.", 5 => "Weapon", 4 => "Armor", 6 => "Card", 7 => "Pet Egg",
        8 => "Pet Accessory", 10 => "Arrow/Ammunition", 11 => "Delay-Consume Usable", 12 => "Shadow Equipment", 18 => "Cash Usable",
        _ => "Unknown Type",
    };

    /// <summary>The type names @aloottype takes and how many letters must match (atcommand.cpp:7159-7176).</summary>
    private static readonly (string Name, int Letters, int Type)[] LootTypeNames =
    [
        ("healing", 3, 0), ("usable", 3, 2), ("etc", 3, 3), ("armor", 3, 4), ("weapon", 3, 5), ("card", 3, 6),
        ("petegg", 4, 7), ("petarmor", 4, 8), ("ammo", 3, 10),
    ];

    /// <summary>strncmp(message, name, letters) == 0.</summary>
    private static bool StartsLike(string message, string name, int letters) =>
        string.CompareOrdinal(message.Length > letters ? message[..letters] : message, name[..letters]) == 0;

    // Ported from rathena src/map/atcommand.cpp:7132-7224 (commit 1c33058), GPL-3.0
    private Result AutolootType(CallContext ctx, string message)
    {
        var (action, rest) = LootAction(message);
        var type = 0;
        if (action < 3) // add or remove
        {
            var named = LootTypeNames.FirstOrDefault(t => StartsLike(rest, t.Name, t.Letters));
            if (named.Name is not null) type = named.Type;
            else
            {
                var n = Scan.Atoi(rest);
                var byId = LootTypeNames.FirstOrDefault(t => t.Type == n);
                if (byId.Name is null) return new(false, M(1480)); // Item type not found.
                type = byId.Type;
            }
        }
        switch (action)
        {
            case 1:
            {
                var r = api.Unit.ChangeAutolootType(ctx, type, add: true);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value switch
                {
                    AutolootChange.Already => new(false, M(1481)), // You're already autolooting this item type.
                    AutolootChange.Full => new(false, M(1482)), // Your autoloottype list has all item types. ...
                    _ => new(true, F(1483, ItemTypeName(type), type)), // Autolooting item type: '%s' {%d}
                };
            }
            case 2:
            {
                var r = api.Unit.ChangeAutolootType(ctx, type, add: false);
                if (!r.Ok) return Failed(new(r.Code));
                return r.Value == AutolootChange.NotListed
                    ? new(false, M(1484)) // You're currently not autolooting this item type.
                    : new(true, F(1485, ItemTypeName(type), type)); // Removed item type: '%s' {%d} from your autoloottype list.
            }
            case 4:
            {
                var r = api.Unit.ResetAutoloot(ctx, items: false);
                return r.Ok ? new(true, M(1491)) : Failed(r); // Your autoloottype list has been reset.
            }
            default:
            {
                var cur = api.Unit.GetAutoloot(ctx);
                if (!cur.Ok) return Failed(new(cur.Code));
                var lines = new List<string> { M(1486), M(1487), M(1488) }; // the help: add / remove, the type list, reset
                if (cur.Value!.Types == 0) lines.Add(M(1489)); // Your autoloottype list is empty.
                else
                {
                    lines.Add(M(1490)); // Item types on your autoloottype list:
                    for (var i = 0; i < ItemTypeMax; i++)
                        if ((cur.Value.Types & (1 << i)) != 0) lines.Add($"  '{ItemTypeName(i)}' {{{i}}}");
                }
                return new(true, string.Join('\n', lines));
            }
        }
    }
}
