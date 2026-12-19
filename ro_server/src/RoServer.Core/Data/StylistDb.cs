// db/stylist.yml: what the stylist window (openstylist) offers for each look and what each option costs.
// Ported from rathena src/map/npc.cpp:125-391 (StylistDatabase::getDefaultLocation, parseCostNode, parseBodyNode) and
// src/map/npc.hpp:49-79 (s_stylist_costs, s_stylist_entry, s_stylist_list), commit 1c33058, GPL-3.0.
// The hair style, hair colour and cloth colour limits are battle_config's (min/max_hair_style ...), read at load as
// rathena does. Body styles are not range-checked (rathena: "#if 0", job specific now).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.LookType;

namespace RoServer.Core.Data;

/// <summary>s_stylist_costs: zeny and the item (or the box holding it) one option takes.</summary>
public sealed class StylistCosts
{
    public long Price { get; set; }
    public int RequiredItem { get; set; }
    public int RequiredItemBox { get; set; }
}

/// <summary>s_stylist_entry: one option of a look; Value is the look value (an item id for the headgear looks).</summary>
public sealed class StylistEntry
{
    public int Look { get; init; }
    public int Index { get; init; }
    public int Value { get; set; }
    public StylistCosts? Human { get; set; }
    public StylistCosts? Doram { get; set; }
}

public sealed class StylistDb
{
    public static StylistDb Empty { get; } = new();

    /// <summary>MAX_ZENY (mmo.hpp:82, INT_MAX).</summary>
    private const long MaxZeny = int.MaxValue;

    private readonly Dictionary<int, Dictionary<int, StylistEntry>> _lists = [];

    /// <summary>"LOOK_" + Look: the looks the stylist supports.</summary>
    private static readonly Dictionary<string, int> Looks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Head_Top"] = LookHeadTop, ["Head_Mid"] = LookHeadMid, ["Head_Bottom"] = LookHeadBottom,
        ["Hair"] = LookHair, ["Hair_Color"] = LookHairColor, ["Clothes_Color"] = LookClothesColor,
        ["Body2"] = LookBody2,
    };

    /// <summary>stylist_db.find(look) then list->entries[index].</summary>
    public StylistEntry? Find(int look, int index) =>
        _lists.TryGetValue(look, out var l) && l.TryGetValue(index, out var e) ? e : null;

    public int Count => _lists.Values.Sum(l => l.Count);

    public static StylistDb Load(RathenaPaths paths, ItemDb items, BattleConfig battle)
    {
        var db = new StylistDb();
        foreach (var n in Bodies(paths, "db/stylist.yml", "STYLIST_DB")) db.Add(n, items, battle);
        return db;
    }

    /// <summary>StylistDatabase::parseBodyNode: options are kept up to where an invalid one stops the node.</summary>
    private void Add(YamlMappingNode node, ItemDb items, BattleConfig battle)
    {
        if (!Has(node, "Look") || !Has(node, "Options")) return;
        if (Str(node, "Look") is not { } lookName || !Looks.TryGetValue(lookName, out var look)) return; // Invalid / unsupported look
        var exists = _lists.TryGetValue(look, out var list);
        list ??= [];
        try
        {
            if (!node.Children.TryGetValue(new YamlScalarNode("Options"), out var o) || o is not YamlSequenceNode options) return;
            foreach (var optionNode in options.Children.OfType<YamlMappingNode>())
            {
                if (!Has(optionNode, "Index") || !short.TryParse(Str(optionNode, "Index"), out var index) || index == 0) return;
                var entryExists = list.TryGetValue(index, out var entry);
                if (!entryExists)
                {
                    if (!Has(optionNode, "Value")) return;
                    entry = new StylistEntry { Look = look, Index = index };
                }
                if (Has(optionNode, "Value"))
                {
                    if (Value(look, Str(optionNode, "Value"), items, battle) is not { } value) return;
                    entry!.Value = value;
                }
                if (Map(optionNode, "CostsHuman") is { } human) { if (!Costs(entry!, false, human, items)) return; }
                else if (!entryExists) entry!.Human = null;
                if (Map(optionNode, "CostsDoram") is { } doram) { if (!Costs(entry!, true, doram, items)) return; }
                else if (!entryExists) entry!.Doram = null;
                if (!entryExists) list[index] = entry!;
            }
        }
        finally
        {
            if (!exists) _lists[look] = list; // put after the options: what was parsed before an error stays
        }
    }

    private static int? Value(int look, string? text, ItemDb items, BattleConfig battle)
    {
        if (text is null) return null;
        switch (look)
        {
            case LookHeadTop:
            case LookHeadMid:
            case LookHeadBottom:
                return items.Get(text)?.Id; // search_aegisname; unknown item stops the node
        }
        if (!uint.TryParse(text, out var u) || u > int.MaxValue) return null;
        var value = (int)u;
        (int Min, int Max)? range = look switch
        {
            LookHair => (battle.Get("min_hair_style", 0), battle.Get("max_hair_style", 23)),
            LookHairColor => (battle.Get("min_hair_color", 0), battle.Get("max_hair_color", 9)),
            LookClothesColor => (battle.Get("min_cloth_color", 0), battle.Get("max_cloth_color", 4)),
            _ => null, // LOOK_BODY2: not checked
        };
        if (range is { } r && (value < r.Min || value > r.Max)) return null;
        return value;
    }

    /// <summary>StylistDatabase::parseCostNode: missing keys keep the old value, or 0 for new costs.</summary>
    private static bool Costs(StylistEntry entry, bool doram, YamlMappingNode node, ItemDb items)
    {
        var costs = (doram ? entry.Doram : entry.Human) ?? new StylistCosts();
        if (Has(node, "Price"))
        {
            if (!uint.TryParse(Str(node, "Price"), out var price)) return false;
            costs.Price = Math.Min(price, MaxZeny); // capping to MAX_ZENY
        }
        if (Has(node, "RequiredItem"))
        {
            if (items.Get(Str(node, "RequiredItem") ?? "") is not { } id) return false;
            costs.RequiredItem = id.Id;
        }
        if (Has(node, "RequiredItemBox"))
        {
            if (items.Get(Str(node, "RequiredItemBox") ?? "") is not { } id) return false;
            costs.RequiredItemBox = id.Id;
        }
        if (doram) entry.Doram = costs; else entry.Human = costs;
        return true;
    }
}
