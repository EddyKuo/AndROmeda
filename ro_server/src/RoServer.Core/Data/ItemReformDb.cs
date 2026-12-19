// Item reform: db/item_reform.yml (ITEM_REFORM_DB) and its imports. Ported from rathena src/map/itemdb.cpp
// (commit 1c33058), GPL-3.0: ItemReformDatabase::parseBodyNode 1917-2194; structs itemdb.hpp:3670-3688.
// Left out: the invalidWarning messages (an invalid entry is skipped, as rathena skips it).
using YamlDotNet.RepresentationModel;
using RoServer.Core.Primitives;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_item_reform_base: what one base item turns into.</summary>
public sealed class ItemReformBase
{
    public int ItemId { get; init; }
    public int MinimumRefine { get; set; }
    public int MaximumRefine { get; set; } = GameConstants.MaxRefine;
    public int RequiredRandomOptions { get; set; }
    public bool CardsAllowed { get; set; } = true;
    /// <summary>Material item id -> amount.</summary>
    public Dictionary<int, int> Materials { get; } = new();
    public int ResultItemId { get; set; }
    public int RefineChange { get; set; }
    public RandomOptionGroup? RandomOptionGroup { get; set; }
    public bool ClearSlots { get; set; }
    public bool RemoveEnchantgrade { get; set; }
}

/// <summary>s_item_reform: the reform item (the one that opens the window) and its base items.</summary>
public sealed class ItemReform
{
    public int ItemId { get; init; }
    public Dictionary<int, ItemReformBase> BaseItems { get; } = new();
}

public sealed class ItemReformDb
{
    private readonly Dictionary<int, ItemReform> _reforms = new();

    public static ItemReformDb Empty { get; } = new();

    public IReadOnlyDictionary<int, ItemReform> Reforms => _reforms;
    public ItemReform? Find(int itemId) => _reforms.GetValueOrDefault(itemId);

    public static ItemReformDb Load(RathenaPaths paths, ItemDb items, RandomOptionDb options)
    {
        var db = new ItemReformDb();
        foreach (var n in Bodies(paths, "db/item_reform.yml", "ITEM_REFORM_DB")) db.Add(n, items, options);
        return db;
    }

    /// <summary>ItemReformDatabase::parseBodyNode.</summary>
    public void Add(YamlMappingNode n, ItemDb items, RandomOptionDb options)
    {
        const int maxRefine = GameConstants.MaxRefine;
        if (Str(n, "Item") is not { } name || items.Get(name) is not { } item) return;
        var e = _reforms.GetValueOrDefault(item.Id);
        var exists = e is not null;
        if (!exists && !Has(n, "BaseItems")) return;
        e ??= new ItemReform { ItemId = item.Id };
        if (n.Children.TryGetValue(new YamlScalarNode("BaseItems"), out var bases) && bases is YamlSequenceNode seq)
            foreach (var bn in seq.Children.OfType<YamlMappingNode>())
            {
                if (Str(bn, "BaseItem") is not { } baseName || items.Get(baseName) is not { } baseItem) return;
                var b = e.BaseItems.GetValueOrDefault(baseItem.Id);
                var baseExists = b is not null;
                if (!baseExists && !Has(bn, "ResultItem")) return;
                b ??= new ItemReformBase { ItemId = baseItem.Id };
                if (Has(bn, "MinimumRefine")) b.MinimumRefine = Math.Min(Int(bn, "MinimumRefine"), maxRefine);
                if (Has(bn, "MaximumRefine")) b.MaximumRefine = Math.Min(Int(bn, "MaximumRefine"), maxRefine);
                if (Has(bn, "RequiredRandomOptions")) b.RequiredRandomOptions = Math.Min(Int(bn, "RequiredRandomOptions"), RandomOptionGroup.MaxOptions);
                if (Has(bn, "CardsAllowed")) b.CardsAllowed = Bool(bn, "CardsAllowed");
                if (bn.Children.TryGetValue(new YamlScalarNode("Materials"), out var mats) && mats is YamlSequenceNode matSeq)
                    foreach (var m in matSeq.Children.OfType<YamlMappingNode>())
                    {
                        if (Str(m, "Material") is not { } mn || items.Get(mn) is not { } mi) return;
                        var known = b.Materials.TryGetValue(mi.Id, out var amount);
                        if (Has(m, "Amount")) amount = Math.Min(Int(m, "Amount"), Items.InventoryOps.MaxAmount);
                        else if (!known) amount = 1;
                        if (amount > 0) b.Materials[mi.Id] = amount;
                        else b.Materials.Remove(mi.Id);
                    }
                if (Str(bn, "ResultItem") is { } rn)
                {
                    if (items.Get(rn) is not { } ri) return;
                    b.ResultItemId = ri.Id;
                }
                if (Has(bn, "ChangeRefine")) b.RefineChange = Math.Clamp(Int(bn, "ChangeRefine"), -maxRefine, maxRefine);
                if (Str(bn, "RandomOptionGroup") is { } group)
                {
                    if (options.Group(group) is not { } g) return;
                    b.RandomOptionGroup = g;
                }
                if (Has(bn, "ClearSlots")) b.ClearSlots = Bool(bn, "ClearSlots");
                if (Has(bn, "RemoveEnchantgrade")) b.RemoveEnchantgrade = Bool(bn, "RemoveEnchantgrade");
                if (!baseExists) e.BaseItems[b.ItemId] = b;
            }
        if (!exists) _reforms[e.ItemId] = e;
    }
}
