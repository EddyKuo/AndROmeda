// Laphine synthesis and upgrade: db/laphine_synthesis.yml (LAPHINE_SYNTHESIS_DB) and db/laphine_upgrade.yml
// (LAPHINE_UPGRADE_DB) with their imports. Ported from rathena src/map/itemdb.cpp (commit 1c33058), GPL-3.0:
// LaphineSynthesisDatabase::parseBodyNode 1531-1694, LaphineUpgradeDatabase::parseBodyNode 1702-1909;
// structs itemdb.hpp:3619-3666. The synthesis rewards are item groups (ItemGroupDb.cs; the shared copy is
// GameData.ItemGroups, Groups points at it).
// Left out: the invalidWarning messages (an invalid entry is skipped, as rathena skips it).
using YamlDotNet.RepresentationModel;
using RoServer.Core.Primitives;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Data;

/// <summary>s_laphine_synthesis.</summary>
public sealed class LaphineSynthesis
{
    public int ItemId { get; init; }
    public int MinimumRefine { get; set; }
    public int MaximumRefine { get; set; } = GameConstants.MaxRefine;
    public int RequiredRequirements { get; set; } = 1;
    /// <summary>Item id -> amount (s_laphine_synthesis_requirement).</summary>
    public Dictionary<int, int> Requirements { get; } = new();
    public int RewardGroupId { get; set; }
}

/// <summary>s_laphine_upgrade.</summary>
public sealed class LaphineUpgrade
{
    public int ItemId { get; init; }
    public List<int> TargetItemIds { get; } = [];
    public int MinimumRefine { get; set; }
    public int MaximumRefine { get; set; } = GameConstants.MaxRefine;
    public int RequiredRandomOptions { get; set; }
    public bool CardsAllowed { get; set; }
    public RandomOptionGroup? RandomOptionGroup { get; set; }
    public int ResultRefine { get; set; }
    public int ResultRefineMinimum { get; set; }
    public int ResultRefineMaximum { get; set; }
}

public sealed class LaphineDb
{

    private readonly Dictionary<int, LaphineSynthesis> _synthesis = new();
    private readonly Dictionary<int, LaphineUpgrade> _upgrade = new();

    public static LaphineDb Empty { get; } = new();

    public IReadOnlyDictionary<int, LaphineSynthesis> Synthesis => _synthesis;
    public IReadOnlyDictionary<int, LaphineUpgrade> Upgrades => _upgrade;
    /// <summary>item_group_db: what a synthesis gives (pc_get_itemgroup).</summary>
    public ItemGroupDb Groups { get; init; } = ItemGroupDb.Empty;

    public LaphineSynthesis? FindSynthesis(int itemId) => _synthesis.GetValueOrDefault(itemId);
    public LaphineUpgrade? FindUpgrade(int itemId) => _upgrade.GetValueOrDefault(itemId);

    /// <summary>groups: the shared item_group_db (GameData.ItemGroups); loaded here when not given (tests).</summary>
    public static LaphineDb Load(RathenaPaths paths, ItemDb items, RandomOptionDb options, ItemGroupDb? groups = null)
    {
        var db = new LaphineDb { Groups = groups ?? ItemGroupDb.Load(paths, items, options) };
        foreach (var n in Bodies(paths, "db/laphine_synthesis.yml", "LAPHINE_SYNTHESIS_DB")) db.AddSynthesis(n, items);
        foreach (var n in Bodies(paths, "db/laphine_upgrade.yml", "LAPHINE_UPGRADE_DB")) db.AddUpgrade(n, items, options);
        return db;
    }

    private static int Refine(YamlMappingNode n, string key) => Math.Min(Int(n, key), MaxRefine);

    /// <summary>LaphineSynthesisDatabase::parseBodyNode.</summary>
    public void AddSynthesis(YamlMappingNode n, ItemDb items)
    {
        if (Str(n, "Item") is not { } name || items.Get(name) is not { } item) return;
        var e = _synthesis.GetValueOrDefault(item.Id);
        var exists = e is not null;
        if (!exists && (!Has(n, "RewardGroup") || !Has(n, "Requirements"))) return;
        e ??= new LaphineSynthesis { ItemId = item.Id };
        if (Str(n, "RewardGroup") is { } group)
        {
            if (Groups.Id(group) is not { } gid || Groups.Get(gid) is null) return; // unknown reward group
            e.RewardGroupId = gid;
        }
        if (Has(n, "RequiredRequirementsCount")) e.RequiredRequirements = Int(n, "RequiredRequirementsCount");
        if (n.Children.TryGetValue(new YamlScalarNode("Requirements"), out var reqs) && reqs is YamlSequenceNode seq)
            foreach (var r in seq.Children.OfType<YamlMappingNode>())
            {
                if (Str(r, "Item") is not { } rn || items.Get(rn) is not { } ri) return;
                var known = e.Requirements.ContainsKey(ri.Id);
                if (Has(r, "Amount")) e.Requirements[ri.Id] = Math.Min(Int(r, "Amount"), Items.InventoryOps.MaxAmount);
                else if (!known) e.Requirements[ri.Id] = 1;
            }
        if (Has(n, "MinimumRefine")) e.MinimumRefine = Refine(n, "MinimumRefine");
        if (Has(n, "MaximumRefine")) e.MaximumRefine = Refine(n, "MaximumRefine");
        if (!exists) _synthesis[e.ItemId] = e;
    }

    /// <summary>LaphineUpgradeDatabase::parseBodyNode.</summary>
    public void AddUpgrade(YamlMappingNode n, ItemDb items, RandomOptionDb options)
    {
        if (Str(n, "Item") is not { } name || items.Get(name) is not { } item) return;
        var e = _upgrade.GetValueOrDefault(item.Id);
        var exists = e is not null;
        if (!exists && !Has(n, "TargetItems")) return;
        e ??= new LaphineUpgrade { ItemId = item.Id };
        if (Str(n, "RandomOptionGroup") is { } group)
        {
            if (options.Group(group) is not { } g) return;
            e.RandomOptionGroup = g;
        }
        if (n.Children.TryGetValue(new YamlScalarNode("TargetItems"), out var targets) && targets is YamlSequenceNode seq)
            foreach (var t in seq.Children.OfType<YamlMappingNode>())
            {
                if (Str(t, "Item") is not { } tn || items.Get(tn) is not { } ti) return;
                if (!e.TargetItemIds.Contains(ti.Id)) e.TargetItemIds.Add(ti.Id);
            }
        if (Has(n, "MinimumRefine")) e.MinimumRefine = Refine(n, "MinimumRefine");
        if (Has(n, "MaximumRefine")) e.MaximumRefine = Refine(n, "MaximumRefine");
        if (Has(n, "RequiredRandomOptions")) e.RequiredRandomOptions = Math.Min(Int(n, "RequiredRandomOptions"), RandomOptionGroup.MaxOptions);
        if (Has(n, "CardsAllowed")) e.CardsAllowed = Bool(n, "CardsAllowed");
        if (Has(n, "ResultRefine")) e.ResultRefine = Refine(n, "ResultRefine");
        if (Has(n, "ResultRefineMinimum")) e.ResultRefineMinimum = Refine(n, "ResultRefineMinimum");
        if (Has(n, "ResultRefineMaximum")) e.ResultRefineMaximum = Refine(n, "ResultRefineMaximum");
        if (!exists) _upgrade[e.ItemId] = e;
    }
}
