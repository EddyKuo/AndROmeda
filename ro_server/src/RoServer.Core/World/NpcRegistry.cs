// Every NPC the server placed, by unit id and by map (rathena npcname_db, map_data.npc[]).
// Written for ro_server; NPCs are registered once at startup and placed on a map when
// the map is first loaded (GameWorld.Map).
//
// Each map also keeps map_data.npc[] as rathena has it, also while the map is not loaded: map_addnpc's grouping
// (map.cpp:2759-2814) when an NPC is registered and npc_remove_map's swap (npc.cpp:3419-3437) when it is removed. rathena
// places every NPC at start and OnInit unloads some afterwards (the prontera mailboxes and Rebellion shops), so an
// unload before the map is loaded here still moves the last NPC into the freed slot (local batch 39).
using System.Collections.Concurrent;
using RoServer.Core.Units;

namespace RoServer.Core.World;

public sealed class NpcRegistry
{
    private readonly ConcurrentDictionary<int, Npc> _byId = new();
    private readonly ConcurrentDictionary<string, Npc> _byExName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, MapNpcs> _byMap = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The NPCs of one map in load order, and map_data.npc[] with npc_num_warp / npc_num_area.</summary>
    private sealed class MapNpcs
    {
        public readonly List<Npc> Loaded = [];
        public readonly List<Npc> Layout = [];
        public int NumWarp, NumArea;
        /// <summary>Taken off _byMap (its last NPC went): an Add that got it from GetOrAdd meanwhile takes a new one.</summary>
        public bool Gone;
    }

    public int Count => _byId.Count;
    public Npc? Get(int id) => _byId.GetValueOrDefault(id);
    /// <summary>npc_name2id: by unique name.</summary>
    public Npc? ByExName(string exName) => _byExName.GetValueOrDefault(exName);
    public IEnumerable<Npc> All => _byId.Values;

    /// <summary>The NPCs registered for a map, in load order.</summary>
    public IReadOnlyList<Npc> OnMap(string map)
    {
        if (!_byMap.TryGetValue(GameWorld.MapName(map), out var list)) return [];
        lock (list) return [.. list.Loaded];
    }

    /// <summary>
    /// map_data.npc[] of the map: map_addnpc's order at registration with npc_remove_map's swaps for the NPCs removed
    /// since. A loaded map keeps its own (MapInstance.Npcs); this one places the NPCs when the map loads and answers
    /// @mapinfo 2 before that.
    /// </summary>
    public IReadOnlyList<Npc> Layout(string map)
    {
        if (!_byMap.TryGetValue(GameWorld.MapName(map), out var list)) return [];
        lock (list) return [.. list.Layout];
    }

    internal void Add(Npc npc)
    {
        _byId[npc.Id] = npc;
        _byExName[npc.ExName] = npc;
        while (true)
        {
            var list = _byMap.GetOrAdd(GameWorld.MapName(npc.MapName), _ => new MapNpcs());
            lock (list)
            {
                if (list.Gone) continue; // Remove took this list away after GetOrAdd handed it out (R5-8)
                list.Loaded.Add(npc);
                npc.LoadedBlockSeq = Npc.NextBlockEvent(); // map_addblock as it is parsed (MapInstance.PlaceNpcs)
                MapInstance.AddInOrder(list.Layout, ref list.NumWarp, ref list.NumArea, npc);
                return;
            }
        }
    }

    /// <summary>npc_unload: forgets an NPC (the copies of a destroyed instance, Instances/InstanceManager.cs).</summary>
    internal void Remove(Npc npc)
    {
        _byId.TryRemove(new KeyValuePair<int, Npc>(npc.Id, npc));
        _byExName.TryRemove(new KeyValuePair<string, Npc>(npc.ExName, npc));
        if (_byMap.TryGetValue(GameWorld.MapName(npc.MapName), out var list))
        {
            lock (list)
            {
                list.Loaded.Remove(npc);
                MapInstance.RemoveInOrder(list.Layout, ref list.NumWarp, ref list.NumArea, npc);
                // taken away in the lock and marked: an Add that already holds this list adds to a new one instead of
                // one nobody can see (code review round 5, R5-8)
                if (list.Loaded.Count == 0 && _byMap.TryRemove(new KeyValuePair<string, MapNpcs>(GameWorld.MapName(npc.MapName), list)))
                    list.Gone = true;
            }
        }
    }
}
