// Item groups: db/item_group_db.yml (ITEM_GROUP_DB) and its imports. Ported from rathena src/map/itemdb.cpp
// (commit 1c33058), GPL-3.0: ItemGroupDatabase::get_random_itemsubgroup 2942-3013,
// parseBodyNode 3365-3737, loadingFinished 3739-3760; structs itemdb.hpp:3301-3307, 3414-3448.
// Giving a group to a player (pc_get_itemgroup) is Items/ItemGroupGiving.cs.
// Left out: adj_rate (battle_config item_group_rate / drop min / max; only GROUP_ALGORITHM_DROP reads it),
// Duration (rental items), UniqueId (pc_generate_unique_id), Named (CARD0_FORGE/CREATE + char id).
// Announced is read here and sent by Items/SpecialItemBroadcast.cs. rathena keeps sub groups and entries in unordered_maps;
// here they are walked in key order, which only changes which entry a RANDOM roll lands on, not the odds.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Data;

/// <summary>e_group_algorithm_type (itemdb.hpp:3301-3307).</summary>
public enum GroupAlgorithm { UseDb = 0, Drop = 1, All = 2, Random = 3, SharedPool = 4 }

/// <summary>s_item_group_entry.</summary>
public sealed class ItemGroupEntry
{
    public int NameId { get; set; }
    public int Rate { get; set; }
    public int Given { get; set; }
    public int Amount { get; set; } = 1;
    public int Duration { get; set; }
    public bool Announced { get; set; }
    public bool UniqueId { get; set; }
    public bool Stacked { get; set; } = true;
    public bool Named { get; set; }
    public int Bound { get; set; }
    public RandomOptionGroup? RandomOptionGroup { get; set; }
    public int RefineMinimum { get; set; }
    public int RefineMaximum { get; set; }
    public int GradeMinimum { get; set; }
    public int GradeMaximum { get; set; }
}

/// <summary>s_item_group_random: one sub group.</summary>
public sealed class ItemSubGroup
{
    public int TotalRate { get; set; }
    public int TotalGiven { get; set; }
    public GroupAlgorithm Algorithm { get; set; } = GroupAlgorithm.SharedPool;
    public SortedDictionary<int, ItemGroupEntry> Data { get; } = new();
}

public sealed class ItemGroup
{
    public int Id { get; init; }
    public SortedDictionary<int, ItemSubGroup> SubGroups { get; } = new();
}

public sealed class ItemGroupDb
{
    private readonly Dictionary<int, ItemGroup> _groups = new();

    public static ItemGroupDb Empty { get; } = new();
    public ItemGroup? Get(int id) => _groups.GetValueOrDefault(id);

    /// <summary>ItemGroupDatabase::item_exists: whether any sub group of the group lists the item.</summary>
    // Ported from rathena src/map/itemdb.cpp:1486-1501 (commit 1c33058), GPL-3.0
    public bool ItemExists(int groupId, int nameId) =>
        Get(groupId) is { } g && g.SubGroups.Values.Any(sub => sub.Data.Values.Any(e => e.NameId == nameId));
    public int Count => _groups.Count;

    /// <summary>e_random_item_group names (IG_*) to ids, read from itemdb.hpp.</summary>
    public IReadOnlyDictionary<string, int> Names { get; private set; } = new Dictionary<string, int>();

    public static ItemGroupDb Load(RathenaPaths paths, ItemDb items, RandomOptionDb options)
    {
        var db = new ItemGroupDb();
        var header = Path.Combine(paths.Root, "src", "map", "itemdb.hpp");
        db.Names = File.Exists(header)
            ? RathenaConstants.ReadEnum(header, "enum e_random_item_group {").ToDictionary(kv => kv.Key, kv => (int)kv.Value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>();
        foreach (var n in Bodies(paths, "db/item_group_db.yml", "ITEM_GROUP_DB")) db.Add(n, items, options);
        db.Finish();
        return db;
    }

    public int? Id(string name) => Names.TryGetValue("IG_" + name, out var id) ? id : null;

    private static readonly Dictionary<string, int> Grades = new(StringComparer.OrdinalIgnoreCase) { ["None"] = 0, ["D"] = 1, ["C"] = 2, ["B"] = 3, ["A"] = 4 };
    private static readonly Dictionary<string, int> BoundNames = new(StringComparer.OrdinalIgnoreCase) { ["None"] = 0, ["Account"] = 1, ["Guild"] = 2, ["Party"] = 3, ["Char"] = 4 };

    /// <summary>ItemGroupDatabase::parseBodyNode.</summary>
    public void Add(YamlMappingNode node, ItemDb items, RandomOptionDb options)
    {
        if (Str(node, "Group") is not { } name || Id(name) is not { } id || id < 1) return; // constant < IG_BLUEBOX
        var group = _groups.GetValueOrDefault(id);
        var exists = group is not null;
        group ??= new ItemGroup { Id = id };
        if (node.Children.TryGetValue(new YamlScalarNode("SubGroups"), out var subs) && subs is YamlSequenceNode subSeq)
            foreach (var sub in subSeq.Children.OfType<YamlMappingNode>())
            {
                if (Has(sub, "Clear")) { group.SubGroups.Remove(Int(sub, "Clear")); continue; }
                if (!Has(sub, "SubGroup") || !Has(sub, "List")) continue;
                var subId = Int(sub, "SubGroup");
                var random = group.SubGroups.GetValueOrDefault(subId);
                var randomExists = random is not null;
                if (random is null) { random = new ItemSubGroup(); group.SubGroups[subId] = random; }
                if (Str(sub, "Algorithm") is { } alg)
                {
                    if (!Enum.TryParse<GroupAlgorithm>(alg, true, out var a)) continue;
                    random.Algorithm = a;
                }
                else if (!randomExists) random.Algorithm = GroupAlgorithm.SharedPool;
                if (sub.Children[new YamlScalarNode("List")] is not YamlSequenceNode list) continue;
                foreach (var it in list.Children.OfType<YamlMappingNode>())
                {
                    if (!Has(it, "Index")) continue;
                    var index = Int(it, "Index");
                    if (Has(it, "Clear"))
                    {
                        if (Bool(it, "Clear")) random.Data.Remove(index);
                        continue;
                    }
                    var entry = random.Data.GetValueOrDefault(index);
                    var entryExists = entry is not null;
                    if (entry is null)
                    {
                        if (!Has(it, "Item")) return;
                        entry = new ItemGroupEntry();
                        random.Data[index] = entry;
                    }
                    ItemData? item;
                    if (Str(it, "Item") is { } itemName)
                    {
                        item = items.Get(itemName);
                        if (item is null) continue;
                    }
                    else item = items.Get(entry.NameId);
                    if (item is null) continue;
                    entry.NameId = item.Id;
                    if (Has(it, "Rate")) entry.Rate = Int(it, "Rate");
                    else if (!entryExists) entry.Rate = 0;
                    if (random.Algorithm == GroupAlgorithm.All && entry.Rate > 0) entry.Rate = 0;
                    if (random.Algorithm != GroupAlgorithm.All && entry.Rate == 0) continue; // "Missing rate, item skipped" (the entry stays)
                    entry.Given = 0;
                    if (Has(it, "Amount")) entry.Amount = Math.Clamp(Int(it, "Amount"), 1, MaxAmount);
                    if (Has(it, "Duration")) entry.Duration = Int(it, "Duration");
                    if (Has(it, "Announced")) entry.Announced = Bool(it, "Announced");
                    if (Has(it, "UniqueId")) entry.UniqueId = Bool(it, "UniqueId");
                    if (Has(it, "Stacked")) entry.Stacked = Bool(it, "Stacked");
                    if (Has(it, "Named")) entry.Named = Bool(it, "Named");
                    if (Str(it, "Bound") is { } b)
                    {
                        if (!BoundNames.TryGetValue(b, out var bound)) continue;
                        entry.Bound = bound;
                    }
                    if (Str(it, "RandomOptionGroup") is { } rog)
                    {
                        if (options.Group(rog) is not { } g) return;
                        entry.RandomOptionGroup = g;
                    }
                    if (Has(it, "RefineMinimum")) entry.RefineMinimum = Math.Min(Int(it, "RefineMinimum"), MaxRefine);
                    if (Has(it, "RefineMaximum")) entry.RefineMaximum = Math.Min(Int(it, "RefineMaximum"), MaxRefine);
                    if (Str(it, "GradeMinimum") is { } gmin) entry.GradeMinimum = Grades.GetValueOrDefault(gmin);
                    if (Str(it, "GradeMaximum") is { } gmax) entry.GradeMaximum = Grades.GetValueOrDefault(gmax);
                }
            }
        if (!exists) _groups[id] = group;
    }

    /// <summary>loadingFinished: drop empty sub groups, sum the rates.</summary>
    private void Finish()
    {
        foreach (var g in _groups.Values)
        {
            foreach (var key in g.SubGroups.Where(s => s.Value.Data.Count == 0).Select(s => s.Key).ToList()) g.SubGroups.Remove(key);
            foreach (var s in g.SubGroups.Values)
            {
                s.TotalGiven = 0;
                s.TotalRate = s.Data.Values.Sum(e => e.Rate);
            }
        }
    }

    /// <summary>get_random_itemsubgroup (USEDB uses the sub group's algorithm).</summary>
    public static ItemGroupEntry? RandomEntry(ItemSubGroup random, IRandom rnd, GroupAlgorithm algorithm = GroupAlgorithm.UseDb)
    {
        if (algorithm == GroupAlgorithm.UseDb) algorithm = random.Algorithm;
        var entries = random.Data.Values.ToList();
        if (entries.Count == 0) return null;
        switch (algorithm)
        {
            case GroupAlgorithm.Drop:
            {
                var e = entries[rnd.Between(0, entries.Count - 1)];
                return rnd.Between(0, 20000) % 10000 < e.Rate ? e : null; // rnd_chance_official(adj_rate, 10000); adj_rate = rate here
            }
            case GroupAlgorithm.All:
                return entries[rnd.Between(0, entries.Count - 1)];
            case GroupAlgorithm.Random:
            {
                if (random.TotalRate <= 0) return null;
                var pos = rnd.Between(1, random.TotalRate);
                var cur = 1;
                foreach (var e in entries)
                {
                    cur += e.Rate;
                    if (cur > pos) return e;
                }
                return null;
            }
            case GroupAlgorithm.SharedPool:
            {
                if (random.TotalRate - random.TotalGiven <= 0) return null;
                var pos = rnd.Between(1, random.TotalRate - random.TotalGiven);
                var cur = 1;
                foreach (var e in entries)
                {
                    cur += e.Rate - e.Given;
                    if (cur <= pos) continue;
                    e.Given++;
                    random.TotalGiven++;
                    if (random.TotalGiven >= random.TotalRate)
                    {
                        random.TotalGiven = 0;
                        foreach (var r in entries) r.Given = 0;
                    }
                    return e;
                }
                return null;
            }
        }
        return null;
    }
}
