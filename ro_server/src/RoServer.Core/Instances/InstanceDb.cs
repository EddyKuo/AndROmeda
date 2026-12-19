// The instance database: db/instance_db.yml with its Renewal and import files (PRD §3.2 #23, #30).
// Ported from rathena src/map/instance.cpp:47-255 InstanceDatabase::parseBodyNode, 257-271
// instance_search_db_name and src/map/instance.hpp:93-121 s_instance_db (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - Warnings for bad entries are not printed; a bad entry is skipped as rathena does.
// - A map is "valid" when the map cache has it (rathena: map_index.txt plus loaded by this map-server).
using RoServer.Core.Data;
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Instances;

/// <summary>s_instance_db: one memorial dungeon.</summary>
public sealed class InstanceData
{
    public int Id { get; init; }
    public string Name { get; set; } = "";
    /// <summary>Seconds the instance lives (TimeLimit, default 3600); see InfiniteLimit.</summary>
    public long Limit { get; set; } = 3600;
    /// <summary>Seconds it lives without players (IdleTimeOut, default 300); see InfiniteTimeout.</summary>
    public long Timeout { get; set; } = 300;
    public bool NoNpc { get; set; }
    public bool NoMapFlag { get; set; }
    public bool Destroyable { get; set; } = true;
    public bool InfiniteLimit { get; set; }
    public bool InfiniteTimeout { get; set; }
    /// <summary>Enter.Map: the first map of the instance.</summary>
    public string EnterMap { get; set; } = "";
    public int EnterX { get; set; }
    public int EnterY { get; set; }
    /// <summary>AdditionalMaps set to true, in file order (maplist).</summary>
    public List<string> MapList { get; } = [];
}

public sealed class InstanceDb
{
    private readonly Dictionary<int, InstanceData> _byId = new();
    private readonly List<int> _order = []; // insertion order, like rathena's map iteration for instance_search_db_name

    public InstanceData? Get(int id) => _byId.GetValueOrDefault(id);
    public int Count => _byId.Count;
    public IEnumerable<InstanceData> All => _order.Select(id => _byId[id]);

    /// <summary>instance_search_db_name: exact, case-sensitive name.</summary>
    public InstanceData? ByName(string name)
    {
        foreach (var id in _order)
            if (string.Equals(_byId[id].Name, name, StringComparison.Ordinal)) return _byId[id];
        return null;
    }

    /// <summary>Test helper: adds or replaces one entry.</summary>
    public void Add(InstanceData d)
    {
        if (!_byId.ContainsKey(d.Id)) _order.Add(d.Id);
        _byId[d.Id] = d;
    }

    public static InstanceDb Load(RathenaPaths paths, IReadOnlyDictionary<string, MapCells> maps)
    {
        var db = new InstanceDb();
        foreach (var node in Bodies(paths, "db/instance_db.yml", "INSTANCE_DB"))
            db.Parse(node, maps);
        return db;
    }

    /// <summary>InstanceDatabase::parseBodyNode.</summary>
    internal void Parse(YamlMappingNode node, IReadOnlyDictionary<string, MapCells> maps)
    {
        if (Str(node, "Id") is not { } idText || !int.TryParse(idText, out var instanceId)) return;
        if (instanceId <= 0) return; // Instance Id is invalid
        var exists = _byId.TryGetValue(instanceId, out var instance);
        if (!exists)
        {
            if (!Has(node, "Name") || !Has(node, "Enter")) return;
            instance = new InstanceData { Id = instanceId };
        }
        if (Str(node, "Name") is { } name)
        {
            if (_byId.Values.Any(i => i.Name == name)) return; // Instance name already exists
            instance!.Name = name;
        }
        if (Str(node, "TimeLimit") is { } limitText)
        {
            if (!long.TryParse(limitText, out var limit)) return;
            instance!.Limit = limit;
            instance.InfiniteLimit = limit == 0; // Infinite duration
        }
        if (Str(node, "IdleTimeOut") is { } idleText)
        {
            if (!long.TryParse(idleText, out var idle)) return;
            instance!.Timeout = idle;
            instance.InfiniteTimeout = idle == 0;
        }
        if (Has(node, "NoNpc")) instance!.NoNpc = Bool(node, "NoNpc");
        if (Has(node, "NoMapFlag")) instance!.NoMapFlag = Bool(node, "NoMapFlag");
        if (Has(node, "Destroyable")) instance!.Destroyable = Bool(node, "Destroyable", true);

        if (Map(node, "Enter") is { } enter)
        {
            if (!Has(enter, "Map") || !Has(enter, "X") || !Has(enter, "Y")) return;
            var map = Str(enter, "Map")!;
            if (!maps.TryGetValue(map, out var cells)) return; // not a valid map
            instance!.EnterMap = cells.Name;
            var x = Int(enter, "X");
            if (x <= 0 || x >= cells.Width) return; // X has to be greater than zero and smaller than xs
            instance.EnterX = x;
            var y = Int(enter, "Y");
            if (y <= 0 || y >= cells.Height) return;
            instance.EnterY = y;
        }

        if (Map(node, "AdditionalMaps") is { } mapNode)
        {
            foreach (var (key, value) in mapNode.Children)
            {
                var m = key.ToString();
                if (!maps.TryGetValue(m, out var cells)) return; // Additional Map is not a valid map, skipping
                if (string.Equals(cells.Name, instance!.EnterMap, StringComparison.OrdinalIgnoreCase)) continue; // already the EnterMap
                if (!bool.TryParse(value.ToString(), out var active)) return;
                if (active) instance.MapList.Add(cells.Name);
                else instance.MapList.Remove(cells.Name);
            }
        }

        if (!exists) Add(instance!);
    }
}
