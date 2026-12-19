// Live instances (memorial dungeons): creation queue, copied maps, duplicated NPCs, timers and destruction.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/instance.cpp:273-312 instance_getsd, 314-325 instance_delete_timer, 327-385 instance_subscription_timer,
//    387-445 instance_startkeeptimer, 447-499 instance_startidletimer, 501-539 instance_stopidletimer,
//    541-600 instance_npcinit / instance_npcdestroy / instance_addnpc, 602-705 instance_create,
//    707-790 instance_addmap, 792-812 instance_generate_mapname, 814-842 instance_mapid,
//    844-924 instance_destroy_command, 926-1027 instance_destroy, 1029-1120 instance_enter,
//    1122-1159 instance_reqinfo, 1161-1203 instance_addusers / instance_delusers
//  - src/map/map.cpp:2819-2894 map_addinstancemap, 2898-2985 map_instancemap_leave, map_instancemap_clean,
//    map_delinstancemap
//  - src/map/npc.cpp:4679-4783 npc_duplicate4instance, npc_instanceinit, npc_instancedestroy
//  - src/map/pc.cpp:6966-6978 (pc_setpos: instance_delusers / instance_addusers on a map change),
//    src/map/map.cpp:2313-2314 (map_quit: instance_delusers), src/map/clif.cpp:18911-18931 clif_instance_info
//  - src/map/script.cpp:21650-21698 script_instancegetid
//
// Differences on purpose:
// - Timers (keep, idle, the creation queue) run on the manager's own actor (Actor) with the game clock; the
//   limits sent to the client are Unix seconds derived from that clock (the start time plus the clock's
//   progress), so a test clock moves them too.
// - The map ids that instance_generate_mapname uses come from MapIdOf (the host sets rathena's map order,
//   MapCatalog); the fallback is the position in the sorted map cache.
// - Each instance map is its own map actor. instance_destroy runs OnInstanceDestroy and sends the players to
//   their save point on that actor, then removes the units and the map in a later job of the same actor. The
//   ZC_MEMORIALDUNGEON_NOTIFY of the destruction reaches a member on (or loading) an instance map right after
//   that map sent them away, and the other members at once (since live batch 38), as in rathena. A player still
//   loading into the map (PendingMap) is sent away too; rathena's map_foreachinmap only finds players already
//   placed on the map (inference: such a player stays pointed at the freed map until its LoadEnd). The owner is
//   free for a new instance at once (like rathena); the 'var store goes away after the last map.
// - "users" is the set of players the manager saw entering (addusers) and leaving (delusers), not map->users.
// - instance_reqinfo / do_reload_instance (@reloadscript) and the reconnect into an instance (pc.cpp:2005-2075,
//   instance_allow_reconnect) are handled by the map server: a player that logs in on a live instance map
//   whose owner it belongs to is counted with EnterMap.
// Left out: map_data_copy beyond the script map flags (the API's map flag table copies them), the channel of
// the map, the quest bubbles and the skill damage adjustments of the map.
using System.Collections.Concurrent;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Instances;

/// <summary>e_instance_notify (instance.hpp:49-55): the type of ZC_MEMORIALDUNGEON_NOTIFY.</summary>
public enum InstanceNotify : uint { Notify = 0, DestroyLiveTimeout = 1, DestroyEnterTimeout = 2, DestroyUserRequest = 3, CreateFail = 4 }

/// <summary>s_instance_data: one live instance.</summary>
public sealed class InstanceRun
{
    public required int InstanceId { get; init; }
    public required InstanceData Db { get; init; }
    public InstanceMode Mode { get; init; }
    public int OwnerId { get; init; }
    /// <summary>INSTANCE_BUSY: the maps exist.</summary>
    public bool Busy { get; internal set; }
    /// <summary>instance_destroy ran; the maps are being removed.</summary>
    public bool Destroyed { get; internal set; }
    /// <summary>keep_limit / idle_limit: Unix seconds, 0 for none.</summary>
    public long KeepLimit { get; internal set; }
    public long IdleLimit { get; internal set; }
    public bool NoNpc { get; internal set; }
    public bool NoMapFlag { get; internal set; }
    internal bool KeepTimerOn, IdleTimerOn;
    internal int KeepGen, IdleGen;
    internal readonly List<(MapInstance Map, string Source)> MapList = [];
    internal readonly HashSet<int> Users = [];
    public IReadOnlyList<(MapInstance Map, string Source)> Maps => MapList;
}

/// <summary>What the script host does for instance NPCs (Core must not reference RoServer.Scripting, F1).</summary>
public interface IInstanceScripts
{
    /// <summary>npc_duplicate4instance: the copy runs its source's script.</summary>
    void Duplicated(Npc source, Npc copy, int instanceId);
    /// <summary>npc_instanceinit / npc_instancedestroy: run_script(script, label, 0, nd->id) when the label exists. Called on the NPC's map actor.</summary>
    void RunLabel(Npc npc, string label);
    /// <summary>npc_unload: the copy is gone.</summary>
    void Removed(Npc npc);
    /// <summary>instance_destroy: the instance variables ('name) are freed.</summary>
    void Destroyed(int instanceId);
}

public sealed class InstanceManager
{
    /// <summary>INSTANCE_INTERVAL: how often the creation queue is looked at again (ms).</summary>
    public const int Interval = 60000;
    /// <summary>script_config.instance_init_event_name / instance_destroy_event_name (script.cpp:310-311).</summary>
    public const string InitLabel = "OnInstanceInit", DestroyLabel = "OnInstanceDestroy";
    /// <summary>INSTANCE_NAME_LENGTH (instance.hpp:26).</summary>
    public const int NameLength = 61;

    private readonly GameWorld _world;
    private readonly Lock _gate = new();
    // _instances and _charMode are written under _gate; their concurrent types let ReqInfoTo and OwnedLive read them
    // without it (the party and guild services call those under their own locks, and _gate comes before them).
    private readonly ConcurrentDictionary<int, InstanceRun> _instances = new();
    private readonly List<int> _wait = []; // instance_wait.id
    private volatile int[] _waitView = []; // a copy of _wait for ReqInfoTo, replaced under _gate whenever _wait changes
    private int _waitGen;
    private int _count = 1; // instance_count
    private readonly Dictionary<(InstanceMode, int), int> _owned = []; // sd/pd/gd/cd->instance_id
    private readonly ConcurrentDictionary<int, InstanceMode> _charMode = new(); // sd->instance_mode
    private readonly ConcurrentDictionary<int, int> _npcInstance = new(); // nd->instance_id
    private readonly long _unixStart;
    private readonly long _clockStart;
    private Dictionary<string, int>? _fallbackIds;

    public InstanceManager(GameWorld world)
    {
        _world = world;
        _unixStart = world.WallClock.UnixSeconds();
        _clockStart = world.Clock.NowMs;
        Actor = new MapActor("@instances", world.Clock);
        Owners = new WorldInstanceOwners(world);
    }

    /// <summary>Runs the instance timers (keep, idle, creation queue).</summary>
    public MapActor Actor { get; }
    public InstanceDb Db => _world.Data.InstanceDb;
    /// <summary>Owner lookups (party, guild, clan); WorldInstanceOwners until those services connect.</summary>
    public IInstanceOwners Owners { get; set; }
    /// <summary>The script host's side of NPC copies; null without scripts.</summary>
    public IInstanceScripts? Scripts { get; set; }
    /// <summary>rathena's map id (map[] index) of a map, for instance_generate_mapname.</summary>
    public Func<string, int>? MapIdOf { get; set; }
    /// <summary>ShowInfo / ShowError lines.</summary>
    public Action<string> Log { get; set; } = static _ => { };
    /// <summary>map_addinstancemap with map flags (no_mapflag false): source and copy. InstanceApiService.InitInstances copies the flag table.</summary>
    public event Action<string, string>? MapFlagsCopied;
    /// <summary>map_delinstancemap: initMapFlags of the copy.</summary>
    public event Action<string>? MapRemoved;

    /// <summary>time(nullptr) on the game clock.</summary>
    public long UnixNow => _unixStart + (_world.Clock.NowMs - _clockStart) / 1000;

    // ------------------------------------------------------------------ lookups

    public InstanceRun? Get(int instanceId) { lock (_gate) return _instances.GetValueOrDefault(instanceId); }
    public IReadOnlyList<InstanceRun> Live { get { lock (_gate) return [.. _instances.Values.OrderBy(r => r.InstanceId)]; } }

    /// <summary>nd->instance_id.</summary>
    public int OfNpc(int npcId) => _npcInstance.GetValueOrDefault(npcId);

    /// <summary>script_instancegetid for a mode other than IM_NONE.</summary>
    public int OfPlayer(Player p, InstanceMode mode)
    {
        if (mode == InstanceMode.None) return 0;
        var owner = Owners.OwnerOf(p, mode);
        if (owner <= 0) return 0;
        if (mode != InstanceMode.Char && !Owners.Exists(mode, owner)) return 0;
        lock (_gate) return _owned.GetValueOrDefault((mode, owner));
    }

    /// <summary>sd->instance_mode: the mode of the instance the player last saw or left.</summary>
    public InstanceMode ModeOf(int charId) { lock (_gate) return _charMode.GetValueOrDefault(charId); }

    /// <summary>instance_generate_mapname: "%04u#%06u" of the source map id and the instance id (map.hpp MAP_NAME_LENGTH 12).</summary>
    public static string GenerateMapName(int mapId, int instanceId) =>
        $"{(uint)mapId % 10000:D4}#{(uint)instanceId % 1000000:D6}";

    internal int MapId(string map)
    {
        if (MapIdOf is { } f) return f(map);
        _fallbackIds ??= _world.Data.Maps.Keys.Order(StringComparer.Ordinal).Select((k, i) => (k, i))
            .ToDictionary(t => t.k, t => t.i, StringComparer.OrdinalIgnoreCase);
        return _fallbackIds.GetValueOrDefault(GameWorld.MapName(map), -1);
    }

    /// <summary>
    /// instance_mapid: the instance's copy of map; the map itself when the instance has no copy of it; null when the
    /// instance is not busy or the map is unknown.
    /// </summary>
    public string? MapOf(string map, int instanceId)
    {
        var cells = _world.Cells(map);
        if (cells is null) return null; // instance_mapid: Map ID does not exist
        lock (_gate)
        {
            if (!_instances.TryGetValue(instanceId, out var run) || !run.Busy || run.Destroyed) return null;
            foreach (var (m, src) in run.MapList)
                if (string.Equals(src, cells.Name, StringComparison.OrdinalIgnoreCase)) return m.Name;
        }
        return cells.Name;
    }

    /// <summary>instance_npcname: "dup_%d_%d" (NAME_LENGTH 24); null without such an NPC or for an instance id ≤ 0.</summary>
    public string? NpcName(string npcName, int instanceId)
    {
        if (instanceId <= 0 || _world.Npcs.ByExName(npcName) is not { } nd) return null;
        var s = $"dup_{instanceId}_{nd.Id}";
        return s.Length > 23 ? s[..23] : s;
    }

    /// <summary>instance_list: the live instances with a copy of srcMap (all when null), optionally of one mode.</summary>
    public List<int> List(string? srcMap, InstanceMode? mode)
    {
        var src = srcMap is null ? null : _world.Cells(srcMap)?.Name;
        var list = new List<(string Map, int Id)>();
        lock (_gate)
            foreach (var run in _instances.Values)
            {
                if (!run.Busy || run.Destroyed || (mode is { } md && run.Mode != md)) continue;
                foreach (var (m, s) in run.MapList)
                    if (src is null || string.Equals(s, src, StringComparison.OrdinalIgnoreCase)) list.Add((m.Name, run.InstanceId));
            }
        // map[] order from instance_start: instance maps are numbered as they were created
        return list.OrderBy(t => t.Id).Select(t => t.Id).Distinct().ToList();
    }

    // ------------------------------------------------------------------ packets (clif_instance_*)

    private IReadOnlyList<Player> Audience(InstanceRun run) => run.Mode switch
    {
        InstanceMode.None => [], // instance_getsd: IM_NONE has no sd
        _ => Owners.Members(run.Mode, run.OwnerId),
    };

    private static byte[] DbName(InstanceData db)
    {
        var b = System.Text.Encoding.Latin1.GetBytes(db.Name);
        return b.Length >= NameLength ? b[..(NameLength - 1)] : b;
    }

    /// <summary>
    /// The members may be on any map (or loading one), so the packet goes straight to the connection: Player.Send's
    /// HeldPackets belongs to the member's own map actor (Wave 0 P0-6, code review round 5 R5-3).
    /// </summary>
    private void Send(InstanceRun run, IPacket packet, Player? except = null)
    {
        foreach (var p in Audience(run)) if (p != except) p.Client.Send(packet);
    }

    /// <summary>clif_instance_create: ZC_MEMORIALDUNGEON_SUBSCRIPTION_INFO.</summary>
    private void SendCreate(InstanceRun run, int num, Player? except = null) =>
        Send(run, new ZcMemorialdungeonSubscriptionInfo { MemorialDungeonName = DbName(run.Db), Num = (ushort)num }, except);

    /// <summary>clif_instance_changewait: ZC_MEMORIALDUNGEON_SUBSCRIPTION_NOTIFY.</summary>
    private void SendChangeWait(InstanceRun run, int num) =>
        Send(run, new ZcMemorialdungeonSubscriptionNotify { Num = (ushort)num });

    /// <summary>clif_instance_status: ZC_MEMORIALDUNGEON_INFO.</summary>
    private void SendStatus(InstanceRun run, Player? except = null) =>
        Send(run, new ZcMemorialdungeonInfo { MemorialDungeonName = DbName(run.Db), DestroyDate = (uint)run.KeepLimit, EnterLimitDate = (uint)run.IdleLimit }, except);

    /// <summary>clif_instance_changestatus: ZC_MEMORIALDUNGEON_NOTIFY.</summary>
    private void SendChangeStatus(InstanceRun run, InstanceNotify type, long limit) =>
        Send(run, new ZcMemorialdungeonNotify { Type = (uint)type, EnterLimitDate = (uint)limit });

    private bool OwnerExists(InstanceRun run) => run.Mode != InstanceMode.None && Owners.Exists(run.Mode, run.OwnerId);

    // ------------------------------------------------------------------ timers

    /// <summary>add_timer on the manager's actor (AddTimer only works on the actor, so the job adds it).</summary>
    private void At(long dueMs, Action job) => Actor.Post(() => Actor.AddTimer(dueMs, _ => job()));

    private void StartDeleteTimer(InstanceRun run, bool keep, long seconds)
    {
        int gen;
        if (keep) { run.KeepTimerOn = true; gen = ++run.KeepGen; }
        else { run.IdleTimerOn = true; gen = ++run.IdleGen; }
        var id = run.InstanceId;
        At(_world.Clock.NowMs + seconds * 1000, () =>
        {
            lock (_gate)
            {
                if (keep ? run.KeepGen != gen || !run.KeepTimerOn : run.IdleGen != gen || !run.IdleTimerOn) return; // delete_timer
                if (keep) run.KeepTimerOn = false; else run.IdleTimerOn = false;
            }
            Destroy(id); // instance_delete_timer
        });
    }

    /// <summary>instance_startkeeptimer.</summary>
    private bool StartKeepTimer(InstanceRun run)
    {
        lock (_gate)
        {
            if (run.KeepTimerOn) return false;
            if (run.Db.InfiniteLimit) return true; // Infinite duration instance
            run.KeepLimit = UnixNow + run.Db.Limit;
            StartDeleteTimer(run, keep: true, run.Db.Limit);
        }
        if (OwnerExists(run)) SendStatus(run); // Notify of the added instance timer
        return true;
    }

    /// <summary>instance_startidletimer.</summary>
    private bool StartIdleTimer(InstanceRun run)
    {
        lock (_gate)
        {
            if (run.IdleTimerOn) return false;
            if (run.Db.InfiniteTimeout) return true;
            run.IdleLimit = UnixNow + run.Db.Timeout;
            StartDeleteTimer(run, keep: false, run.Db.Timeout);
        }
        if (OwnerExists(run)) SendStatus(run);
        return true;
    }

    /// <summary>instance_stopidletimer: the party came back.</summary>
    private bool StopIdleTimer(InstanceRun run)
    {
        lock (_gate)
        {
            if (!run.IdleTimerOn) return false;
            run.IdleLimit = 0;
            run.IdleTimerOn = false;
            run.IdleGen++;
        }
        if (OwnerExists(run)) SendChangeStatus(run, InstanceNotify.Notify, run.IdleLimit);
        return true;
    }

    // ------------------------------------------------------------------ create

    /// <summary>
    /// instance_create: -4 no free instances, -3 the owner has one already, -2 owner not found or bad mode,
    /// -1 unknown instance name; otherwise the new instance id.
    /// </summary>
    public int Create(int ownerId, string name, InstanceMode mode)
    {
        var db = Db.ByName(name);
        if (db is null)
        {
            Log($"instance_create: Unknown instance {name} creation was attempted.");
            return -1;
        }
        Player? sd = null;
        InstanceRun run;
        int instanceId;
        lock (_gate)
        {
            switch (mode)
            {
                case InstanceMode.None:
                    break;
                case InstanceMode.Char:
                    if ((sd = _world.OnlineByChar(ownerId)) is null)
                    {
                        Log($"instance_create: Character {ownerId} not found for instance '{name}'.");
                        return -2;
                    }
                    if (_owned.ContainsKey((mode, ownerId))) return -3; // Player already instancing
                    break;
                case InstanceMode.Party or InstanceMode.Guild or InstanceMode.Clan:
                    if (!Owners.Exists(mode, ownerId))
                    {
                        Log($"instance_create: {mode} {ownerId} not found for instance '{name}'.");
                        return -2;
                    }
                    if (_owned.ContainsKey((mode, ownerId))) return -3; // already instancing
                    break;
                default:
                    Log($"instance_create: Unknown mode {(int)mode} for owner_id {ownerId} and name {name}.");
                    return -2;
            }
            if (_count <= 0) return -4;
            instanceId = _count++;
            run = new InstanceRun { InstanceId = instanceId, Db = db, Mode = mode, OwnerId = ownerId };
            _instances[instanceId] = run;
            if (mode != InstanceMode.None) _owned[(mode, ownerId)] = instanceId;
            // IM_PARTY: the party leader, IM_GUILD: the master (member[0]) gets instance_mode
            if (mode is InstanceMode.Party or InstanceMode.Guild)
                sd = Owners.Members(mode, ownerId).FirstOrDefault(p => Owners.IsLeader(p, mode, ownerId));
            if (sd is not null) _charMode[sd.CharId] = mode;
            _wait.Add(instanceId);
            _waitView = [.. _wait];
        }
        SendCreate(run, _wait.Count);
        SubscriptionTimer();
        Log($"[Instance] Created: {name} ({instanceId})");
        StartKeepTimer(run); // Start the instance timer on instance creation
        return instanceId;
    }

    /// <summary>instance_subscription_timer: makes the maps of the first instance in the queue.</summary>
    private void SubscriptionTimer()
    {
        InstanceRun? run;
        lock (_gate)
        {
            if (_wait.Count == 0) return;
            run = _instances.GetValueOrDefault(_wait[0]);
            if (run is null) return;
        }
        var ret = AddMap(run.InstanceId);
        // If no maps are created, tell the owner to wait
        if (ret == 0 && OwnerExists(run)) SendChangeWait(run, 0xffff);
        List<int> rest;
        lock (_gate)
        {
            if (_wait.Count > 0 && _wait[0] == run.InstanceId) _wait.RemoveAt(0);
            _waitView = [.. _wait];
            rest = [.. _wait];
        }
        for (var i = 0; i < rest.Count; i++)
            if (!run.Busy && OwnerExists(run)) SendChangeWait(run, i + 1);
        if (rest.Count > 0)
        {
            var gen = ++_waitGen;
            At(_world.Clock.NowMs + Interval, () => { if (gen == _waitGen) SubscriptionTimer(); });
        }
    }

    /// <summary>instance_addmap: the instance's maps and NPCs; 0 on failure, else the map count.</summary>
    public int AddMap(int instanceId)
    {
        if (instanceId <= 0) return 0;
        InstanceRun? run;
        lock (_gate)
        {
            run = _instances.GetValueOrDefault(instanceId);
            if (run is null || run.Busy) return 0; // If the instance isn't idle, we can't do anything
            run.Busy = true;
            if (!run.Db.InfiniteTimeout)
            {
                run.IdleLimit = UnixNow + run.Db.Timeout;
                StartDeleteTimer(run, keep: false, run.Db.Timeout);
            }
            run.NoMapFlag = run.Db.NoMapFlag;
            run.NoNpc = run.Db.NoNpc;
        }
        var db = run.Db;
        var first = AddInstanceMap(db.EnterMap, instanceId, db.NoMapFlag);
        if (first is null)
        {
            Log($"instance_addmap: Failed to create initial map for instance '{db.Name}' ({instanceId}).");
            return 0;
        }
        lock (_gate) run.MapList.Add((first, db.EnterMap));
        foreach (var src in db.MapList)
        {
            var m = AddInstanceMap(src, instanceId, db.NoMapFlag);
            if (m is null)
            {
                Log($"instance_addmap: No maps added to instance '{db.Name}' ({instanceId}).");
                return 0;
            }
            lock (_gate) run.MapList.Add((m, src));
        }
        if (!db.NoNpc) AddNpcs(run); // Create NPCs on all maps
        if (OwnerExists(run)) SendStatus(run); // Inform the owner of the created instance
        return run.MapList.Count;
    }

    /// <summary>map_addinstancemap: copies the cells of src under the generated name.</summary>
    private MapInstance? AddInstanceMap(string src, int instanceId, bool noMapFlag)
    {
        var cells = _world.Cells(src);
        if (cells is null) return null;
        if (cells.Name.Length > 20)
        {
            Log($"map_addinstancemap: Map name \"{cells.Name}\" is too long.");
            return null;
        }
        var name = GenerateMapName(MapId(cells.Name), instanceId);
        var copy = cells.CopyAs(name); // Reallocate cells (with the source map's cell flags)
        var m = _world.AddInstanceMap(copy, instanceId, cells.Name);
        if (m is null) return null;
        if (!noMapFlag) MapFlagsCopied?.Invoke(cells.Name, name);
        Log($"[Instance] Created map '{name}' from '{cells.Name}'.");
        return m;
    }

    /// <summary>instance_addnpc: copies the NPCs of the source maps, then runs their OnInstanceInit.</summary>
    private void AddNpcs(InstanceRun run)
    {
        var copies = new List<(MapInstance Map, List<Npc> Npcs)>();
        foreach (var (m, src) in run.MapList.ToList())
        {
            var list = new List<Npc>();
            foreach (var snd in _world.Npcs.OnMap(src))
                if (Duplicate(snd, m, run) is { } nd) list.Add(nd);
            copies.Add((m, list));
        }
        // Now run their OnInstanceInit
        foreach (var (m, list) in copies)
            m.Actor.Post(() =>
            {
                foreach (var nd in list)
                    if (nd.Subtype == NpcSubtype.Script && nd.Map == m) Scripts?.RunLabel(nd, InitLabel);
            });
    }

    /// <summary>npc_duplicate4instance: "dup_&lt;instance id&gt;_&lt;source id&gt;" on the instance map.</summary>
    private Npc? Duplicate(Npc snd, MapInstance m, InstanceRun run)
    {
        if (snd.Map is { InstanceId: > 0 }) return null; // only NPCs of real maps are sources
        var newName = $"dup_{run.InstanceId}_{snd.Id}";
        if (_world.Npcs.ByExName(newName) is not null)
        {
            Log($"npc_duplicate4instance: the npcname ({newName}) is already in use while trying to duplicate npc {snd.ExName} in instance {run.InstanceId}.");
            return null;
        }
        NpcSpawn spawn;
        if (snd.Subtype == NpcSubtype.Warp)
        {
            // Adjust destination, if instanced
            if (snd.Spawn.WarpMap is not { } dest || _world.Cells(dest) is not { } dm) return null;
            var imap = dm.Name;
            lock (_gate)
                foreach (var (im, src) in run.MapList)
                    if (string.Equals(src, dm.Name, StringComparison.OrdinalIgnoreCase)) { imap = im.Name; break; }
            spawn = snd.Spawn with
            {
                Map = m.Name, X = snd.X, Y = snd.Y, Name = [], ExName = newName, Class = Npc.WarpClass, WarpMap = imap,
                Source = "INSTANCING",
            };
        }
        else
        {
            spawn = snd.Spawn with { Map = m.Name, X = snd.X, Y = snd.Y, Dir = (int)snd.Dir, ExName = newName, Source = "INSTANCING" };
            if (snd.Subtype != NpcSubtype.Script) spawn = spawn with { TouchXs = -1, TouchYs = -1 };
        }
        var nd = new Npc(spawn, _world.NewUnitId())
        {
            // copy the original npc state (npc_enable_target with dnd->state)
            IsInvisible = snd.IsInvisible,
            Option = snd.Option,
        };
        _npcInstance[nd.Id] = run.InstanceId; // nd->instance_id
        _world.Npcs.Add(nd); // strdb_put(npcname_db, ...)
        if (nd.Subtype == NpcSubtype.Script) Scripts?.Duplicated(snd, nd, run.InstanceId);
        m.Actor.Post(() => m.PlaceNpc(nd)); // map_addnpc + map_addblock + clif_spawn
        return nd;
    }

    // ------------------------------------------------------------------ destroy

    /// <summary>
    /// instance_destroy: false when there is no such instance. done runs once everything instance_destroy does in its one
    /// call has gone out (the warps off the maps and the notices), on the last map's actor; not when false.
    /// </summary>
    public bool Destroy(int instanceId, Action? done = null)
    {
        InstanceRun? run;
        var type = InstanceNotify.Notify;
        List<int> rest = [];
        var idleStatus = false;
        var wasQueued = false;
        lock (_gate)
        {
            if (!_instances.TryGetValue(instanceId, out run)) return false;
            if (!run.Busy)
            {
                var i = _wait.IndexOf(instanceId);
                if (i >= 0)
                {
                    _wait.RemoveAt(i);
                    _waitView = [.. _wait];
                    wasQueued = true;
                    rest = [.. _wait];
                }
            }
            else
            {
                var now = UnixNow;
                if (run.KeepLimit != 0 && run.KeepLimit <= now) type = InstanceNotify.DestroyLiveTimeout;
                else if (run.IdleLimit != 0 && run.IdleLimit <= now) type = InstanceNotify.DestroyEnterTimeout;
                else type = InstanceNotify.DestroyUserRequest;
                run.Destroyed = true;
            }
            // map_delinstancemap's warps run instance_delusers while the instance is still INSTANCE_BUSY; the last one
            // out starts the idle timer (its clif_instance_status), unless it already runs; delete_timer comes after
            idleStatus = run.Busy && !run.IdleTimerOn && run.Users.Count > 0 && !run.Db.InfiniteTimeout;
            if (idleStatus) run.IdleLimit = UnixNow + run.Db.Timeout;
            // delete_timer for keep and idle
            run.KeepTimerOn = run.IdleTimerOn = false;
            run.KeepGen++;
            run.IdleGen++;
        }
        if (wasQueued)
        {
            for (var i = 0; i < rest.Count; i++)
                if (Get(rest[i]) is { Busy: false } && OwnerExists(run)) SendChangeWait(run, i + 1);
            if (rest.Count > 0)
            {
                var gen = ++_waitGen;
                At(_world.Clock.NowMs + Interval, () => { if (gen == _waitGen) SubscriptionTimer(); });
            }
        }
        List<(MapInstance Map, string Source)> maps;
        lock (_gate)
        {
            if (run.Mode != InstanceMode.None && _owned.GetValueOrDefault((run.Mode, run.OwnerId)) == instanceId)
                _owned.Remove((run.Mode, run.OwnerId));
            _instances.TryRemove(instanceId, out _);
            maps = [.. run.MapList];
        }
        Log($"[Instance] Destroyed: {run.Db.Name} ({instanceId})");
        // clif_instance_changestatus / changewait (instance.cpp:1019-1024) comes after map_delinstancemap kicked the
        // players out (993-999, map.cpp:2950-2951), all in one call. The maps are other actors here: a member who is
        // on (or loading) one of them hears it right after their warp on that map's actor, everyone else now (live
        // batch 38).
        IPacket? notice = run.Mode == InstanceMode.None ? null
            : type != InstanceNotify.Notify ? new ZcMemorialdungeonNotify { Type = (uint)type, EnterLimitDate = 0 }
            : new ZcMemorialdungeonSubscriptionNotify { Num = 0xffff };
        // instance_startidletimer's clif_instance_status from the last warp (instance.cpp:1201-1219, 466-482): before the
        // warps and every ZC_MEMORIALDUNGEON_NOTIFY (live batch 42)
        if (idleStatus && OwnerExists(run)) SendStatus(run);
        var onMaps = maps.Select(x => x.Map).ToHashSet();
        var inside = new HashSet<Player>();
        if (notice is not null)
            foreach (var p in Audience(run))
                if (onMaps.Contains(p.Map ?? p.PendingMap!)) inside.Add(p);
                else p.Client.Send(notice); // another map's actor (R5-3)
        if (maps.Count == 0)
        {
            Scripts?.Destroyed(instanceId);
            done?.Invoke();
            return true;
        }
        // Run OnInstanceDestroy on all NPCs in the instance, then map_delinstancemap
        var left = maps.Count;
        var kicking = maps.Count;
        foreach (var (m, _) in maps)
            m.Actor.Post(() =>
            {
                foreach (var nd in m.Npcs.ToList())
                    if (nd.Subtype == NpcSubtype.Script) Scripts?.RunLabel(nd, DestroyLabel);
                var kicked = KickOut(m);
                List<Player> tell;
                lock (inside)
                {
                    tell = [.. kicked.Where(inside.Remove)];
                    if (Interlocked.Decrement(ref kicking) == 0) // members who moved on meanwhile
                    {
                        tell.AddRange(inside);
                        inside.Clear();
                    }
                }
                // map_instancemap_clean after the warps posted by KickOut; the notice after the warps too
                m.Actor.Post(() =>
                {
                    foreach (var p in tell) p.Client.Send(notice!); // the members were warped off this map (R5-3)
                    Clean(m);
                    if (Interlocked.Decrement(ref left) == 0)
                    {
                        Scripts?.Destroyed(instanceId);
                        done?.Invoke();
                    }
                });
            });
        return true;
    }

    /// <summary>map_instancemap_leave: pc_setpos_savepoint for everyone on (or coming to) the map.</summary>
    private List<Player> KickOut(MapInstance m)
    {
        List<Player> kicked = [];
        foreach (var p in _world.Online.ToList())
        {
            if ((p.Map ?? p.PendingMap) != m) continue;
            var c = p.Character;
            _ = _world.WarpAsync(p, c.SaveMap, c.SaveX, c.SaveY);
            kicked.Add(p);
        }
        return kicked;
    }

    /// <summary>map_instancemap_clean + the rest of map_delinstancemap.</summary>
    private void Clean(MapInstance m)
    {
        foreach (var nd in m.Npcs.ToList())
        {
            _world.Npcs.Remove(nd); // npc_unload
            m.UnplaceNpc(nd);
            _npcInstance.TryRemove(nd.Id, out _);
            if (nd.Subtype == NpcSubtype.Script) Scripts?.Removed(nd);
        }
        foreach (var u in m.Units.ToList())
            if (u is not Player) m.Remove(u, VanishType.OutOfSight); // mobs and the rest (unit_free)
        _world.RemoveInstanceMap(m);
        MapRemoved?.Invoke(m.Name);
    }

    /// <summary>
    /// instance_destroy_command (the Destroy button, CZ_MEMORIALDUNGEON_COMMAND): the owner of a character instance,
    /// the party leader or the guild master destroys a destroyable instance.
    /// </summary>
    public bool DestroyCommand(Player p)
    {
        var mode = ModeOf(p.CharId);
        var instanceId = 0;
        switch (mode)
        {
            case InstanceMode.Char:
                instanceId = OfPlayer(p, InstanceMode.Char);
                break;
            case InstanceMode.Party or InstanceMode.Guild:
                var owner = Owners.OwnerOf(p, mode);
                if (owner <= 0 || !Owners.Exists(mode, owner)) return false;
                instanceId = OfPlayer(p, mode);
                if (instanceId == 0 || !Owners.IsLeader(p, mode, owner)) return false; // not the party leader / guild master
                break;
        }
        if (instanceId == 0 || Get(instanceId) is not { } run) return false; // Checks above failed
        if (!run.Db.Destroyable) return false; // Instance is flagged as non-destroyable
        Destroy(instanceId);
        // Check for any other active instances and display their info
        LoadEnd(p);
        return true;
    }

    // ------------------------------------------------------------------ enter, users, info

    /// <summary>instance_enter: checks the owner, then pc_setpos to the instance's copy of the entry map.</summary>
    public InstanceEnterResult Enter(Player p, int instanceId, string name, int x, int y)
    {
        var db = Db.ByName(name);
        if (db is null)
        {
            Log($"instance_enter: Unknown instance \"{name}\".");
            return InstanceEnterResult.Other;
        }
        // If one of the two coordinates was not given or is below zero, use the entry point from the database
        if (x < 0 || y < 0) { x = db.EnterX; y = db.EnterY; }
        InstanceRun? run = null;
        InstanceMode mode;
        if (instanceId <= 0) mode = InstanceMode.Party; // Default party checks will be used
        else
        {
            run = Get(instanceId);
            if (run is null || run.Destroyed) return InstanceEnterResult.NoInstance;
            mode = run.Mode;
        }
        switch (mode)
        {
            case InstanceMode.None:
                break;
            case InstanceMode.Char:
                if (OfPlayer(p, InstanceMode.Char) == 0) return InstanceEnterResult.NoInstance; // Player must have an instance
                if (run!.OwnerId != p.CharId) return InstanceEnterResult.Other;
                break;
            default:
                var owner = Owners.OwnerOf(p, mode);
                if (owner == 0 || !Owners.Exists(mode, owner)) return InstanceEnterResult.NoMember; // must be in the instance party/guild/clan
                if (OfPlayer(p, mode) == 0 || run is null) return InstanceEnterResult.NoInstance; // must have an instance
                if (run.OwnerId != owner) return InstanceEnterResult.Other;
                break;
        }
        if (run is null || !run.Busy || run.Destroyed) return InstanceEnterResult.Other;
        if (run.Db.Id != db.Id) return InstanceEnterResult.Other;
        if (MapOf(db.EnterMap, instanceId) is not { } map || _world.Map(map) is not { } target) return InstanceEnterResult.Other;
        if (!target.Cells.Walkable(x, y)) return InstanceEnterResult.Other; // pc_setpos fails
        _ = _world.WarpNow(p, map, x, y, clrtype: VanishType.OutOfSight); // instance_enter: pc_setpos(..., CLR_OUTSIGHT) (instance.cpp:1134)
        return InstanceEnterResult.Ok;
    }

    /// <summary>instance_addusers: someone entered; stop the idle timer, start the keep timer.</summary>
    public bool AddUsers(int instanceId, int charId)
    {
        var run = Get(instanceId);
        if (run is null || !run.Busy || run.Destroyed) return false;
        lock (_gate) run.Users.Add(charId);
        StopIdleTimer(run);
        StartKeepTimer(run);
        return true;
    }

    /// <summary>instance_delusers: someone left; the idle timer starts when nobody is inside anymore.</summary>
    public bool DelUsers(int instanceId, int charId)
    {
        var run = Get(instanceId);
        if (run is null || !run.Busy || run.Destroyed) return false;
        int users;
        lock (_gate)
        {
            run.Users.Remove(charId);
            users = run.Users.Count;
        }
        if (users == 0) StartIdleTimer(run);
        return true;
    }

    /// <summary>pc_setpos: a map change between instances updates the users of both (pc.cpp:6966-6978).</summary>
    public void MapChanged(Player p, MapInstance? from, MapInstance to)
    {
        var curr = from?.InstanceId ?? 0;
        var next = to.InstanceId;
        if (curr == next) return;
        if (curr > 0)
        {
            DelUsers(curr, p.CharId);
            if (Get(curr) is { } run) lock (_gate) _charMode[p.CharId] = run.Mode; // Store mode for the destroy button
        }
        if (next > 0) AddUsers(next, p.CharId);
    }

    /// <summary>map_quit: the player leaves the server.</summary>
    public void PlayerQuit(Player p)
    {
        var m = p.Map ?? p.PendingMap;
        if (m is { InstanceId: > 0 }) DelUsers(m.InstanceId, p.CharId);
    }

    /// <summary>
    /// pc_setpos_lastpoint with instance_allow_reconnect (Renewal default): whether a player that logs in on an
    /// instance map may stay there (the owner matches).
    /// </summary>
    public bool MayReconnect(Player p, MapInstance m)
    {
        if (m.InstanceId <= 0) return true;
        var run = Get(m.InstanceId);
        if (run is null || !run.Busy || run.Destroyed) return false;
        return run.Mode switch
        {
            InstanceMode.None => true,
            InstanceMode.Char => run.OwnerId == p.CharId,
            _ => Owners.OwnerOf(p, run.Mode) == run.OwnerId,
        };
    }

    /// <summary>instance_reqinfo (the guild service uses ReqInfoTo instead, live batch 43).</summary>
    public bool ReqInfo(Player p, int instanceId)
    {
        var run = Get(instanceId);
        if (run is null) return false;
        if (!run.Busy)
        {
            int pos;
            lock (_gate) pos = _wait.IndexOf(instanceId);
            if (pos >= 0)
            {
                SendCreate(run, pos + 1);
                lock (_gate) _charMode[p.CharId] = run.Mode;
            }
        }
        else if (!run.Destroyed)
        {
            var mapInstance = (p.Map ?? p.PendingMap)?.InstanceId ?? 0;
            if (mapInstance == 0 || mapInstance == instanceId)
            {
                SendStatus(run);
                lock (_gate) _charMode[p.CharId] = run.Mode;
            }
        }
        return true;
    }

    /// <summary>
    /// party / guild / clan::instance_id read without the gate: the owner's live instance, 0 for none. For the party and
    /// guild services, which hold their own lock (the gate comes before it, so they may not wait on it).
    /// </summary>
    public int OwnedLive(InstanceMode mode, int ownerId)
    {
        if (ownerId <= 0) return 0;
        var id = 0;
        foreach (var r in _instances.Values)
            if (r.Mode == mode && r.OwnerId == ownerId && !r.Destroyed && (id == 0 || r.InstanceId < id)) id = r.InstanceId;
        return id;
    }

    /// <summary>
    /// instance_reqinfo from inside guild_recv_info / guild_member_added / party_recv_info, which run with the guild or
    /// party lock held: the same checks as ReqInfo, but clif_send's GUILD / PARTY target is the audience the caller
    /// passes (the member sds, guild.cpp:904-905, 1147-1148, party.cpp:364-365, clif.cpp:592-668) and nothing here
    /// takes the gate, so the packets go out in the caller's order instead of after it (live batch 43).
    /// </summary>
    public bool ReqInfoTo(Player p, int instanceId, IReadOnlyList<Player> audience)
    {
        if (!_instances.TryGetValue(instanceId, out var run)) return false;
        if (!run.Busy)
        {
            var pos = Array.IndexOf(_waitView, instanceId);
            if (pos >= 0)
            {
                var packet = new ZcMemorialdungeonSubscriptionInfo { MemorialDungeonName = DbName(run.Db), Num = (ushort)(pos + 1) };
                foreach (var m in audience) m.Send(packet);
                _charMode[p.CharId] = run.Mode;
            }
        }
        else if (!run.Destroyed)
        {
            var mapInstance = (p.Map ?? p.PendingMap)?.InstanceId ?? 0;
            if (mapInstance == 0 || mapInstance == instanceId)
            {
                var packet = new ZcMemorialdungeonInfo { MemorialDungeonName = DbName(run.Db), DestroyDate = (uint)run.KeepLimit, EnterLimitDate = (uint)run.IdleLimit };
                foreach (var m in audience) m.Send(packet);
                _charMode[p.CharId] = run.Mode;
            }
        }
        return true;
    }

    /// <summary>clif_instance_info: the instances of the character, party, guild and clan (clif_loadConfirm, on CZ_BLOCKING_PLAY_CANCEL).</summary>
    public void LoadEnd(Player p)
    {
        foreach (var mode in (ReadOnlySpan<InstanceMode>)[InstanceMode.Char, InstanceMode.Party, InstanceMode.Guild, InstanceMode.Clan])
            if (OfPlayer(p, mode) is var id and > 0) ReqInfo(p, id);
    }

    /// <summary>
    /// instance_warpall: pc_setpos(CLR_TELEPORT) of the owner's members on the instance maps to the instance's copy of map.
    /// Value = players warped; null when the map or instance is not found.
    /// </summary>
    public int? WarpAll(int instanceId, string map, int x, int y, bool skipDead)
    {
        if (instanceId <= 0 || MapOf(map, instanceId) is not { } target) return null;
        var run = Get(instanceId);
        if (run is null) return null;
        List<MapInstance> maps;
        lock (_gate) maps = run.MapList.Select(t => t.Map).ToList();
        var n = 0;
        foreach (var p in _world.Online.ToList())
        {
            var on = p.Map ?? p.PendingMap;
            if (on is null || !maps.Contains(on)) continue;
            if (skipDead && p.IsDead) continue;
            if (run.Mode != InstanceMode.None && Owners.OwnerOf(p, run.Mode) != run.OwnerId) continue;
            _ = _world.WarpAsync(p, target, x, y);
            n++;
        }
        return n;
    }

    /// <summary>do_final_instance: destroys every instance.</summary>
    public void DestroyAll()
    {
        foreach (var r in Live) Destroy(r.InstanceId);
    }
}
