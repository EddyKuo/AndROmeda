// Instance maps in the world (rathena map_addinstancemap / map_delinstancemap, src/map/map.cpp:2819-2985,
// commit 1c33058, GPL-3.0): a copied map gets its own name and map actor, lives next to the maps of the map
// cache and goes away with its instance. Instances/InstanceManager.cs decides when.
using RoServer.Core.Data;

namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    private readonly Lock _instanceGate = new();
    private volatile RoServer.Core.Instances.InstanceManager? _instances; // double-checked below
    private readonly System.Collections.Concurrent.ConcurrentDictionary<MapInstance, CancellationTokenSource> _instanceLoops = new();

    /// <summary>Live instances (instance.cpp); created on first use, its timer actor runs like a map's.</summary>
    public RoServer.Core.Instances.InstanceManager Instances
    {
        get
        {
            if (_instances is { } m) return m;
            lock (_instanceGate)
            {
                if (_instances is null)
                {
                    var created = new RoServer.Core.Instances.InstanceManager(this);
                    if (RunActors) _ = Task.Run(() => created.Actor.RunAsync(_stop.Token));
                    _instances = created;
                }
                return _instances;
            }
        }
    }

    /// <summary>The cells of a loaded map or live instance map, else of the map cache; null when unknown.</summary>
    public MapCells? Cells(string name)
    {
        name = MapName(name);
        if (_maps.TryGetValue(name, out var loaded)) return loaded.Cells; // a loaded map's own cells (setcell changes)
        if (Data.Maps.TryGetValue(name, out var cells)) return cells;
        return null;
    }

    /// <summary>Whether name is a map of the map cache or a live instance map (map_mapname2mapid &gt;= 0).</summary>
    public bool HasMap(string name) => Cells(name) is not null;

    private MapInstance? InstanceMap(string name) =>
        _maps.TryGetValue(MapName(name), out var m) && m.InstanceId > 0 ? m : null;

    /// <summary>
    /// The map of a character that is not in the world, by the name a client has files for. ro_server saves the inner
    /// name of an instance's copy ("1076#000002") where rathena saves the source map and the instance id apart
    /// (pc_makesavestatus, pc.cpp:1412-1421); a client that is told the inner name finds no map and ends. An instance
    /// that is gone leads to the save point, as pc_setpos_lastpoint does (pc.cpp:2024-2029).
    /// </summary>
    public string ClientMapName(string lastMap, string saveMap) =>
        lastMap.Contains('#') ? InstanceMap(lastMap)?.ClientName ?? saveMap : lastMap;

    /// <summary>map_addinstancemap: a new map on its own actor; null when the name is taken.</summary>
    internal MapInstance? AddInstanceMap(MapCells cells, int instanceId, string sourceMap)
    {
        if (Data.Maps.ContainsKey(cells.Name)) return null;
        var m = new MapInstance(cells, Clock)
        {
            Data = Data, RaiseEvent = e => RaiseEvent(e), InstanceId = instanceId, InstanceSource = sourceMap,
        };
        if (!_maps.TryAdd(cells.Name, m)) return null;
        m.Actor.Post(() => m.PlaceNpcs(this)); // sets World; the copies are placed by the instance manager
        if (SpawnMobs) m.Actor.Post(() => Units.MobAi.Start(m)); // AI timers for script monsters (no spawn lines copied)
        var loop = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _instanceLoops[m] = loop;
        if (RunActors) m.Actor.Post(() => Status.NaturalHeal.Start(m)); // status_natural_heal_timer (Status/NaturalHeal.cs)
        if (RunActors) _ = Task.Run(() => m.Actor.RunAsync(loop.Token));
        return m;
    }

    /// <summary>map_delinstancemap: the map leaves the world and its actor stops.</summary>
    internal void RemoveInstanceMap(MapInstance m)
    {
        _maps.TryRemove(new KeyValuePair<string, MapInstance>(m.Name, m));
        if (_instanceLoops.TryRemove(m, out var loop))
        {
            loop.Cancel();
            loop.Dispose(); // the linked source holds a registration on _stop until disposed (Wave 0 P0-7)
        }
        // a monster on its way here (Units/MobWarp.cs) arrives in rathena (unit_warp has no gap) and is then freed with
        // the map (map_instancemap_clean: unit_free); its arrival job will not run on the stopped actor
        foreach (var u in DropTransitTo(m))
            if (u is Units.Mob md) Units.MobWarp.Freed(md);
    }
}
