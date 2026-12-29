// db/map_drops.yml (with its Renewal and import files): what every monster, or one kind of monster, drops on a map beside
// its own drops (the illusion maps, bio labs and the like). Ported from rathena src/map/mob.cpp:6941-7105
// MapDropDatabase::parseBodyNode / parseDrop and src/map/mob.hpp:308-327 (commit 1c33058), GPL-3.0.
// The rolls are Items/MobRewards.cs (mob.cpp:3372-3422).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_map_drops: by the entry's Index, read in that order (rathena keeps hash maps, whose order means nothing).</summary>
public sealed class MapDrops
{
    /// <summary>GlobalDrops: for every monster of the map. The rates are of 100000.</summary>
    public SortedDictionary<int, MobDrop> Globals { get; } = [];
    /// <summary>SpecificDrops: monster id to its entries. The rates are of 100000.</summary>
    public Dictionary<int, SortedDictionary<int, MobDrop>> Specific { get; } = [];
}

public sealed class MapDropDb
{
    /// <summary>The rates' denominator (parseDrop: "exceeds maximum of 100000").</summary>
    public const int MaxRate = 100000;

    private readonly Dictionary<string, MapDrops> _maps = new(StringComparer.Ordinal);

    public static MapDropDb Empty { get; } = new();

    public IReadOnlyDictionary<string, MapDrops> Maps => _maps;

    /// <summary>map_drop_db.find. An instance map asks for the map it was copied from (mob.cpp:3376-3380).</summary>
    public MapDrops? Find(string map) => _maps.GetValueOrDefault(map);

    public static MapDropDb Load(RathenaPaths paths, ItemDb items, MobDb mobs, RandomOptionDb options, Func<string, bool> mapExists,
        Action<string>? warn = null)
    {
        var db = new MapDropDb();
        foreach (var n in Bodies(paths, "db/map_drops.yml", "MAP_DROP_DB")) db.Parse(n, items, mobs, options, mapExists, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, ItemDb items, MobDb mobs, RandomOptionDb options, Func<string, bool> mapExists, Action<string>? warn)
    {
        if (Str(node, "Map") is not { } map || !mapExists(map)) return; // silently ignored: it might be on another map-server
        var exists = _maps.TryGetValue(map, out var drops);
        drops ??= new MapDrops();
        foreach (var it in List(node, "GlobalDrops"))
            if (!ParseDrop(it, drops.Globals, items, options, warn)) return;
        foreach (var it in List(node, "SpecificDrops"))
        {
            if (Str(it, "Monster") is not { } name || !Has(it, "Drops")) return;
            if (mobs.Get(name) is not { } mob)
            {
                warn?.Invoke($"map_drops: Unknown monster \"{name}\".");
                return;
            }
            if (!drops.Specific.TryGetValue(mob.Id, out var own)) drops.Specific[mob.Id] = own = [];
            foreach (var d in List(it, "Drops"))
                if (!ParseDrop(d, own, items, options, warn)) return;
        }
        if (!exists) _maps[map] = drops;
    }

    private static IEnumerable<YamlMappingNode> List(YamlMappingNode n, string key) =>
        n.Children.TryGetValue(new YamlScalarNode(key), out var v) && v is YamlSequenceNode seq ? seq.Children.OfType<YamlMappingNode>() : [];

    /// <summary>MapDropDatabase::parseDrop: a known index changes the entry, rate 0 takes it away; false gives up the whole node.</summary>
    private static bool ParseDrop(YamlMappingNode n, SortedDictionary<int, MobDrop> drops, ItemDb items, RandomOptionDb options, Action<string>? warn)
    {
        if (!Has(n, "Index")) return false;
        var index = Int(n, "Index");
        var exists = drops.TryGetValue(index, out var drop);
        if (!exists && (!Has(n, "Item") || !Has(n, "Rate"))) return false;
        drop ??= new MobDrop(0, 0, StealProtected: true);
        if (Str(n, "Item") is { } itemName)
        {
            if (items.Get(itemName) is not { } item)
            {
                warn?.Invoke($"map_drops: Item {itemName} does not exist.");
                return false;
            }
            drop = drop with { ItemId = item.Id };
        }
        if (Has(n, "Rate"))
        {
            var rate = Int(n, "Rate");
            if (rate == 0 && exists)
            {
                drops.Remove(index);
                return true;
            }
            if (rate is < 1 or > MaxRate)
            {
                warn?.Invoke($"map_drops: Rate {rate} is not within 1 and {MaxRate}.");
                return false;
            }
            drop = drop with { Rate = rate };
        }
        if (Str(n, "RandomOptionGroup") is { } group)
        {
            if (options.Group(group) is not { } g)
            {
                warn?.Invoke($"map_drops: Unknown random option group \"{group}\".");
                return false;
            }
            drop = drop with { Options = g };
        }
        drops[index] = drop;
        return true;
    }
}
