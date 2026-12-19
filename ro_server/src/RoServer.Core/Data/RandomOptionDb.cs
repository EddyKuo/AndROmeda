// Item random options: db/item_randomopt_db.yml (RANDOM_OPTION_DB) and db/item_randomopt_group.yml (and their imports)
// (RANDOM_OPTION_GROUP). Ported from rathena src/map/itemdb.cpp (commit 1c33058), GPL-3.0:
// RandomOptionDatabase::parseBodyNode 4468-4517, loadingFinished 4519-4540 (RDMOPT_ constants),
// RandomOptionGroupDatabase::add_option 4579-4653 (s_random_opt_group::apply is Items/RandomOptionApply.cs),
// RandomOptionGroupDatabase::parseBodyNode 4739-4842; structs itemdb.hpp:3347-3377.
// Left out: the duplicate-name warnings (a duplicate name is skipped silently, as rathena skips it).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_random_opt_data: one random option and the bonus script it runs (getrandomoptinfo reads the item's values).</summary>
public sealed class RandomOptionData
{
    public int Id { get; init; }
    public string Name { get; set; } = "";
    public string? Script { get; set; }
}

/// <summary>s_random_opt_group_entry.</summary>
public sealed record RandomOptionGroupEntry(int Id, int MinValue, int MaxValue, int Param, int Chance);

/// <summary>s_random_opt_group: options that must be applied per slot, then up to MaxRandom random ones.</summary>
public sealed class RandomOptionGroup
{
    /// <summary>MAX_ITEM_RDM_OPT (mmo.hpp).</summary>
    public const int MaxOptions = 5;

    public int Id { get; init; }
    public string Name { get; set; } = "";
    /// <summary>Slot (0-based) -> candidates; rathena keeps a std::map, so slots are read in key order.</summary>
    public SortedDictionary<int, List<RandomOptionGroupEntry>> Slots { get; } = new();
    public int MaxRandom { get; set; }
    public List<RandomOptionGroupEntry> RandomOptions { get; set; } = [];
}

public sealed class RandomOptionDb
{
    private readonly Dictionary<int, RandomOptionData> _options = new();
    private readonly Dictionary<int, RandomOptionGroup> _groups = new();

    public static RandomOptionDb Empty { get; } = new();

    public IReadOnlyDictionary<int, RandomOptionData> Options => _options;
    public IReadOnlyDictionary<int, RandomOptionGroup> Groups => _groups;

    public RandomOptionData? Option(int id) => _options.GetValueOrDefault(id);
    public RandomOptionGroup? Group(int id) => _groups.GetValueOrDefault(id);
    public RandomOptionGroup? Group(string name) => _groups.Values.FirstOrDefault(g => g.Name == name);
    public int? OptionId(string name) => _options.Values.FirstOrDefault(o => o.Name == name)?.Id;

    /// <summary>RandomOptionDatabase::loadingFinished: every option as the script constant RDMOPT_&lt;Option&gt;.</summary>
    public IEnumerable<(string Name, int Value)> Constants => _options.Values.Select(o => ("RDMOPT_" + o.Name, o.Id));

    public static RandomOptionDb Load(RathenaPaths paths)
    {
        var db = new RandomOptionDb();
        foreach (var n in Bodies(paths, "db/item_randomopt_db.yml", "RANDOM_OPTION_DB")) db.AddOption(n);
        foreach (var n in Bodies(paths, "db/item_randomopt_group.yml", "RANDOM_OPTION_GROUP")) db.AddGroup(n);
        return db;
    }

    /// <summary>RandomOptionDatabase::parseBodyNode.</summary>
    public void AddOption(YamlMappingNode n)
    {
        var id = Int(n, "Id", -1);
        if (id is < 0 or > ushort.MaxValue) return;
        var opt = _options.GetValueOrDefault(id);
        var exists = opt is not null;
        if (!exists && (!Has(n, "Option") || !Has(n, "Script"))) return;
        opt ??= new RandomOptionData { Id = id };
        if (Str(n, "Option") is { } name)
        {
            if (opt.Name != name && _options.Values.Any(o => o.Name == name)) return; // duplicate name, skipping
            opt.Name = name;
        }
        if (Str(n, "Script") is { } script) opt.Script = script;
        if (!exists) _options[id] = opt;
    }

    /// <summary>RandomOptionGroupDatabase::add_option; null when the entry is invalid (the whole group is skipped then).</summary>
    private RandomOptionGroupEntry? Entry(YamlMappingNode n)
    {
        if (Str(n, "Option") is not { } optName || OptionId(optName) is not { } id) return null;
        var min = (short)Int(n, "MinValue");
        var max = (short)Int(n, "MaxValue");
        if (min > max) max = (short)(min + 1);
        return new RandomOptionGroupEntry(id, min, max, (sbyte)Int(n, "Param"), Int(n, "Chance"));
    }

    /// <summary>RandomOptionGroupDatabase::parseBodyNode.</summary>
    public void AddGroup(YamlMappingNode n)
    {
        var id = Int(n, "Id", -1);
        if (id is < 0 or > ushort.MaxValue) return;
        var g = _groups.GetValueOrDefault(id);
        var exists = g is not null;
        if (!exists && !Has(n, "Group")) return;
        g ??= new RandomOptionGroup { Id = id };
        if (Str(n, "Group") is { } name)
        {
            if (g.Name != name && _groups.Values.Any(o => o.Name == name)) return;
            g.Name = name;
        }
        if (n.Children.TryGetValue(new YamlScalarNode("Slots"), out var slots) && slots is YamlSequenceNode slotSeq)
            foreach (var slotNode in slotSeq.Children.OfType<YamlMappingNode>())
            {
                if (g.Slots.Count >= RandomOptionGroup.MaxOptions) break; // "Reached maximum ... Skipping the remaining slots"
                var slot = Int(slotNode, "Slot");
                if (slot is < 1 or > RandomOptionGroup.MaxOptions) return;
                if (!slotNode.Children.TryGetValue(new YamlScalarNode("Options"), out var opts) || opts is not YamlSequenceNode optSeq) return;
                var entries = new List<RandomOptionGroupEntry>();
                foreach (var o in optSeq.Children.OfType<YamlMappingNode>())
                {
                    if (Entry(o) is not { } e) return;
                    entries.Add(e);
                }
                g.Slots[slot - 1] = entries;
            }
        if (Has(n, "MaxRandom")) g.MaxRandom = Math.Min(Int(n, "MaxRandom"), RandomOptionGroup.MaxOptions);
        else if (!exists) g.MaxRandom = 0;
        if (n.Children.TryGetValue(new YamlScalarNode("Random"), out var random) && random is YamlSequenceNode randomSeq)
        {
            g.RandomOptions = [];
            foreach (var o in randomSeq.Children.OfType<YamlMappingNode>())
            {
                if (Entry(o) is not { } e) return;
                g.RandomOptions.Add(e);
            }
        }
        if (!exists) _groups[id] = g;
    }
}
