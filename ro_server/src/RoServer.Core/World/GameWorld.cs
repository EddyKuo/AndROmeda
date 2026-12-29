// All maps and the online players (rathena map server globals: map[], id_db, nick_db).
// Map instances are created on first use; each runs on its own MapActor.
using System.Collections.Concurrent;
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.World;

public sealed partial class GameWorld(GameData data, IGameClock clock)
{
    private readonly ConcurrentDictionary<string, MapInstance> _maps = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<int, Player> _byAccount = new();
    private readonly ConcurrentDictionary<int, (Unit Unit, MapInstance Map)> _unitMaps = new();

    /// <summary>map_id2bl for callers on other actors: the unit with this id and the map it is on (null when none).</summary>
    public (Unit Unit, MapInstance Map)? UnitAt(int id) => _unitMaps.TryGetValue(id, out var e) ? e : null;
    internal void UnitPlaced(Unit unit, MapInstance map) => _unitMaps[unit.Id] = (unit, map);
    /// <summary>
    /// The units the index has on <paramref name="map"/>: a thread-safe snapshot for callers on another actor (review
    /// I1). The positions may be one step behind the map actor.
    /// </summary>
    public List<Unit> UnitsOn(MapInstance map) => [.. _unitMaps.Values.Where(e => e.Map == map).Select(e => e.Unit)];
    internal void UnitRemoved(Unit unit, MapInstance map) => _unitMaps.TryRemove(new KeyValuePair<int, (Unit, MapInstance)>(unit.Id, (unit, map)));
    private readonly ConcurrentDictionary<int, (Unit Unit, MapInstance To)> _inTransit = new();
    /// <summary>
    /// A monster between two map actors (Units/MobWarp.cs): off the old map, not on the new one yet. rAthena's map_id2bl
    /// still finds such a unit with bl->prev == nullptr ("could be warping, do not process", mob.cpp:1536-1537).
    /// </summary>
    public bool InTransit(int id) => _inTransit.ContainsKey(id);
    internal void BeginTransit(Unit unit, MapInstance to) => _inTransit[unit.Id] = (unit, to);
    /// <summary>Takes the unit out of transit; false when it was not in transit (already arrived or dropped).</summary>
    internal bool EndTransit(Unit unit) => _inTransit.TryRemove(unit.Id, out _);
    /// <summary>The units in transit to <paramref name="to"/>, taken out of transit (the map is going away).</summary>
    internal List<Unit> DropTransitTo(MapInstance to)
    {
        var dropped = new List<Unit>();
        foreach (var (id, e) in _inTransit)
            if (e.To == to && _inTransit.TryRemove(new KeyValuePair<int, (Unit, MapInstance)>(id, e))) dropped.Add(e.Unit);
        return dropped;
    }
    private readonly ConcurrentDictionary<string, Player> _byName = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>map_charid2sd: the same players as _byAccount, keyed by char id (one character per account is online).</summary>
    private readonly ConcurrentDictionary<int, Player> _byChar = new();
    private readonly CancellationTokenSource _stop = new();

    public GameData Data { get; } = data;
    public IGameClock Clock { get; } = clock;
    /// <summary>
    /// time(nullptr) and localtime for the game rules (mail days, rentals, quest limits, guild master delay ...); the
    /// system clock unless a test or tool sets another (Core/Time.cs WallClock).
    /// </summary>
    public TimeProvider WallClock { get; set; } = TimeProvider.System;
    /// <summary>When false, map actors are pumped by the caller (tests) instead of their own loop.</summary>
    public bool RunActors { get; init; } = true;

    public MapInstance? Map(string name)
    {
        name = MapName(name);
        if (!Data.Maps.TryGetValue(name, out var cells)) return InstanceMap(name); // GameWorld.Instances.cs
        if (_maps.TryGetValue(cells.Name, out var loaded)) return loaded;
        // One map instance per map: ConcurrentDictionary.GetOrAdd may run its factory on two threads at once and keep
        // only one result, and the other one's actor (spawned monsters, AI and regen timers) kept running unseen
        // (perf3, 2026-12-18). The lock makes the setup run once; the first jobs are still posted before anyone else
        // can see the map.
        lock (_mapCreate)
        {
            if (_maps.TryGetValue(cells.Name, out loaded)) return loaded;
            var m = new MapInstance(cells.ForMap(), Clock) { Data = Data, RaiseEvent = e => RaiseEvent(e) }; // own setcell layer
            m.Actor.Post(() => m.PlaceNpcs(this)); // NPCs registered for this map (MapInstance.Npcs.cs)
            if (SpawnMobs) m.Actor.Post(() => Spawner.StartMap(m, Data, NewUnitId)); // mobs and AI timers (Spawner.cs)
            if (RunActors) m.Actor.Post(() => Status.NaturalHeal.Start(m)); // status_natural_heal_timer (Status/NaturalHeal.cs)
            if (!_maps.TryAdd(cells.Name, m)) return _maps[cells.Name]; // an instance map took the name meanwhile
            if (RunActors) _ = Task.Run(() => m.Actor.RunAsync(_stop.Token));
            return m;
        }
    }
    private readonly Lock _mapCreate = new();

    public IEnumerable<MapInstance> LoadedMaps => _maps.Values;

    /// <summary>The map when it is loaded (a real map already in use, or an instance map); null otherwise.</summary>
    public MapInstance? LoadedMap(string name) => _maps.TryGetValue(MapName(name), out var m) ? m : null;

    /// <summary>Where map code sends Game API events (PRD §5.5); GameApiFacade connects it to its event bus.</summary>
    public Action<RoServer.GameApi.GameEvent> RaiseEvent { get; set; } = static _ => { };

    /// <summary>
    /// Runs a job on the NPC event actor after the jobs already posted there (the script host sets it); null without
    /// scripts. The kill loops use it to wait for a monster's event label before the next kill (MonsterApiService.KillInTurn).
    /// </summary>
    public Action<Action>? AfterNpcEvents { get; set; }

    /// <summary>
    /// intif_storage_save for a player (the persistence host sets it): call on the player's map queue; the snapshot is
    /// taken there, written elsewhere, then <c>then</c> runs on the queue that owns the player once the write is done
    /// and new items have their DbId. Null without a database (the caller goes on at once).
    /// </summary>
    public Action<Units.Player, MapInstance, Action>? SaveThen { get; set; }

    /// <summary>NPC units by id, unique name and map; placed when their map loads.</summary>
    public NpcRegistry Npcs { get; } = new();

    /// <summary>Runs NPC scripts for clicks and OnTouch areas; null until the script host is connected.</summary>
    public Units.INpcScripts? NpcScripts { get; set; }

    /// <summary>
    /// pc_close_npc (pc.cpp:9726-9766): ends the character's NPC dialog and script. closeButton: flag 1 (the close
    /// button for an open window); false: flag 2 (nothing is sent). GameApiFacade connects it; a no-op without it.
    /// </summary>
    public Action<int, Api.CancelReason, bool> CloseNpc { get; set; } = static (_, _, _) => { };

    private RoServer.Core.Social.GuildService? _guilds;
    /// <summary>Guilds of every map (guild.cpp + int_guild.cpp in one world-level service, Social/GuildService.cs).</summary>
    public RoServer.Core.Social.GuildService Guilds => LazyInitializer.EnsureInitialized(ref _guilds, () => new RoServer.Core.Social.GuildService(this));

    private Battle.Duels? _duels;
    /// <summary>Duels of every map (duel.cpp, Battle/Duels.cs).</summary>
    public Battle.Duels Duels => LazyInitializer.EnsureInitialized(ref _duels, () => new Battle.Duels(this));

    private Battle.Battlegrounds? _bgs;
    /// <summary>Battleground teams and queues (battleground.cpp, Battle/Battlegrounds.cs).</summary>
    public Battle.Battlegrounds Battlegrounds => LazyInitializer.EnsureInitialized(ref _bgs, () => new Battle.Battlegrounds(this));

    /// <summary>
    /// Writes economy changes (NPC buy/sell, storage, trade) in one database transaction (PRD §3.2 #8, §5.8);
    /// null runs them in memory only (tests without a database). Items/EconomyCommit.cs.
    /// </summary>
    public Items.IEconomyStore? Economy { get; set; }

    private Items.IMarketStore? _market;
    /// <summary>The map flag table (World/MapFlags.cs), read by Core systems and written through World.SetMapFlag.</summary>
    public MapFlags MapFlags { get; } = new();

    /// <summary>
    /// Cart, vending, buying store and mail writes (Items/MarketStore.cs). RoServer.Host sets the PostgreSQL store;
    /// without one, mails and carts are kept in memory.
    /// </summary>
    /// <summary>Marketshop stock rows (table market, Economy/NpcMarket.cs); null keeps the stock in memory only.</summary>
    public Economy.IMarketShopStore? MarketShops { get; set; }

    /// <summary>Barter stock rows (table barter, Economy/NpcBarter.cs); null keeps the stock in memory only.</summary>
    public Economy.IBarterStore? BarterShops { get; set; }

    /// <summary>GM command log rows (table atcommandlog, World/AtCommandLog.cs); null logs nothing.</summary>
    public IAtCommandLogStore? AtCommandLogStore { get; set; }

    /// <summary>The barter NPCs were made (NpcBarter.CreateNpcs): @reloadbarterdb has something to reload.</summary>
    public bool BarterNpcsMade { get; set; }

    public Items.IMarketStore Market
    {
        get => LazyInitializer.EnsureInitialized(ref _market, () => new Items.MemoryMarketStore(OnlineByName));
        set => _market = value;
    }

    /// <summary>Registers an NPC (npc_create_npc: new unit id) and shows it at once when its map is already loaded.</summary>
    public Units.Npc AddNpc(Units.NpcSpawn spawn)
    {
        var npc = new Units.Npc(spawn, NewUnitId());
        Npcs.Add(npc);
        if (_maps.TryGetValue(MapName(spawn.Map), out var m)) m.Actor.Post(() => m.PlaceNpc(npc));
        return npc;
    }

    /// <summary>
    /// npc_unload for one NPC (content reload, Host/ContentSetup.cs): forgets it and takes it off its map when the
    /// map is loaded. Returns when the map has done it.
    /// </summary>
    public void RemoveNpc(Units.Npc npc)
    {
        ForgetDynamicNpc(npc);
        Npcs.Remove(npc);
        if (!_maps.TryGetValue(MapName(npc.MapName), out var m)) return;
        if (m.Actor.IsCurrent) m.UnplaceNpc(npc);
        else if (MapActor.InAnyActor && MapActor.Current is not { WaitsOnMaps: true }) m.Actor.Post(() => m.UnplaceNpc(npc)); // no cross-actor wait (perf48)
        else m.Actor.Ask(() => { m.UnplaceNpc(npc); return 0; }).Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// npc_unload from a script (unloadnpc): the name registry forgets it now; its map takes it off at once when this is
    /// its actor or before returning to a caller that may wait (outside actors, the NPC event actor), after the current job
    /// when called from another map actor (map actors never wait on each other, review I1).
    /// </summary>
    public void UnloadNpc(Units.Npc npc)
    {
        ForgetDynamicNpc(npc); // npc.cpp:3575-3586
        Npcs.Remove(npc);
        if (!_maps.TryGetValue(MapName(npc.MapName), out var m)) return; // not loaded: never placed
        if (m.Actor.IsCurrent) m.UnplaceNpc(npc);
        else if (MapActor.InAnyActor && MapActor.Current is not { WaitsOnMaps: true }) m.Actor.Post(() => m.UnplaceNpc(npc));
        else m.Actor.Ask(() => { m.UnplaceNpc(npc); return 0; }).Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>When false, maps start without monsters (tests that need empty maps).</summary>
    public bool SpawnMobs { get; init; } = true;

    private int _lastUnitId = StartNpcNum - 1;
    /// <summary>START_NPC_NUM (map.hpp): ids for monsters and other server-made units (npc_get_new_npc_id).</summary>
    public const int StartNpcNum = 110000000;
    public int NewUnitId() => Interlocked.Increment(ref _lastUnitId);

    /// <summary>"prontera.gat" and "prontera" are the same map.</summary>
    public static string MapName(string name) =>
        name.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    public bool TryAddOnline(Player p)
    {
        if (!_byAccount.TryAdd(p.AccountId, p)) return false;
        _byChar[p.CharId] = p;
        if (_byName.TryAdd(p.Character.Name, p))
        {
            if (p.Map is null && p.PendingMap is { } loading) Units.MobAi.Wake(loading); // MobAi.HardTimer finds it in Online now
            return true;
        }
        _byChar.TryRemove(new KeyValuePair<int, Player>(p.CharId, p));
        _byAccount.TryRemove(p.AccountId, out _);
        return false;
    }
    public void RemoveOnline(Player p)
    {
        if (Battle.Battlegrounds.BgIdOf(p) != 0) Battlegrounds.Leave(p, true, true); // map_quit: bg_team_leave(sd, true, true)
        if (Battle.BattlegroundQueues.QueueIdOf(p) > 0) Battlegrounds.Queues.Leave(p, false); // map_quit: bg_queue_leave(sd, false)
        Duels.Quit(p); // unit_free: duel_reject (and duel_leave when still in one)
        _byAccount.TryRemove(new KeyValuePair<int, Player>(p.AccountId, p));
        _byChar.TryRemove(new KeyValuePair<int, Player>(p.CharId, p));
        _byName.TryRemove(new KeyValuePair<string, Player>(p.Character.Name, p));
    }
    public Player? OnlineByAccount(int aid) => _byAccount.GetValueOrDefault(aid);
    public Player? OnlineByName(string name) => _byName.GetValueOrDefault(name);
    public Player? OnlineByChar(int charId) => _byChar.GetValueOrDefault(charId);
    /// <summary>
    /// Every player online. Walks the dictionary without a copy: ConcurrentDictionary.Values takes every lock of the table and
    /// copies it, and MobAi.HardTimer reads this on each map every 100 ms (2026-12-18 load run: the top lock contention).
    /// The enumerator is safe while players log in or out and visits the buckets in the same order as Values.
    /// </summary>
    public IEnumerable<Player> Online => OnlineWalk();

    private IEnumerable<Player> OnlineWalk()
    {
        foreach (var kv in _byAccount) yield return kv.Value;
    }

    /// <summary>The enter / leave steps every map of this world runs, and the plugin listeners on them (UnitMapLifecycle).</summary>
    public UnitMapLifecycle MapLifecycle { get; } = new();

    /// <summary>Plugin item use hooks (Items/ItemUseHooks.cs), checked where pc_useitem runs the item script.</summary>
    public Items.ItemUseHooks ItemUseHooks { get; } = new();

    public void Stop() => _stop.Cancel();

    /// <summary>
    /// pc_setpos: take the player off their map (CLR_TELEPORT), point them at the new one and
    /// send ZC_NPCACK_MAPMOVE; the client answers CZ_NOTIFY_ACTORINIT and the new map's actor
    /// places them. x = y = 0 picks a random walkable cell (map_search_freecell).
    /// </summary>
    public async Task<bool> WarpAsync(Player p, string mapName, int x, int y, IRandom? random = null, VanishType clrtype = VanishType.Teleport) =>
        await Warp(p, mapName, x, y, random, clrtype, post: false);

    /// <summary>
    /// WarpAsync for a caller that does not wait for the warp: the job is posted to the player's map with
    /// MapActor.Request, so any actor may call it (an Ask from another map's actor is the review I1 violation: Debug
    /// builds throw it into the task a "_ = WarpAsync" drops, Release builds log it). Wave 0 P0-6.
    /// </summary>
    public Task<bool> WarpPost(Player p, string mapName, int x, int y, IRandom? random = null, VanishType clrtype = VanishType.Teleport)
    {
        var t = Warp(p, mapName, x, y, random, clrtype, post: true);
        t.ContinueWith(f => Console.Error.WriteLine($"warp of {p.Character.Name} to {mapName}: {f.Exception!.GetBaseException().Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return t;
    }

    /// <summary>
    /// pc_setpos run in place when the caller already is the player's map actor, else WarpPost: a script command that
    /// warps its own player and goes on (bg_join, instance_enter) must send ZC_NPCACK_MAPMOVE before the script's next
    /// packet, the ZC_CLOSE_DIALOG of its end (script.cpp:10512-10516), as rathena does (live batch 44, bgl).
    /// </summary>
    public Task<bool> WarpNow(Player p, string mapName, int x, int y, IRandom? random = null, VanishType clrtype = VanishType.Teleport) =>
        (p.Map ?? p.PendingMap) is { } at && at.Actor.IsCurrent
            ? Warp(p, mapName, x, y, random, clrtype, post: true, inline: true)
            : WarpPost(p, mapName, x, y, random, clrtype);

    private Task<bool> Warp(Player p, string mapName, int x, int y, IRandom? random, VanishType clrtype, bool post, bool inline = false)
    {
        var target = Map(mapName);
        if (target is null) return Task.FromResult(false);
        if (!target.Cells.InBounds(x, y)) x = y = 0; // pc_setpos: invalid coordinates, make it random (pc.cpp:7086-7090)
        if (x == 0 && y == 0)
        {
            random ??= new SeededRandom(Environment.TickCount);
            var found = false;
            for (var i = 0; i < 1000 && !found; i++)
            {
                x = random.Next(target.Cells.Width);
                y = random.Next(target.Cells.Height);
                found = target.Cells.Walkable(x, y);
            }
            if (!found) return Task.FromResult(false);
        }
        // A given cell is used even when nobody can walk on it, as pc_setpos does: the rebirth NPC sends archers to
        // payon 69,100 (npc/jobs/valkyrie.txt). Callers that refuse such a cell (@warp) check it themselves.
        var from = p.Map ?? p.PendingMap;
        if (from is null) return Task.FromResult(false);
        Func<bool> job = () =>
        {
            // sd->prev == nullptr: still loading `from`. pc_setpos then sends no ZC_NPCACK_MAPMOVE, it only tags the player
            // for a rewarp (pc.cpp:7115-7120), and clif_parse_LoadEndAck sends the map change to where the player is
            // headed by then (clif.cpp:10761-10765). Code review round 5, R5-4 (needs a live compare)
            var loading = p.Map != from;
            if (loading && p.PendingMap != from) return false;
            // pc_setpos: instance_delusers / instance_addusers (pc.cpp:6967-6978) come before bg_team_leave and
            // unit_remove_map_pc, so the instance status (ZC_MEMORIALDUNGEON_NOTIFY) goes out before the vanish (live batch 43)
            _instances?.MapChanged(p, from, target);
            if (p.Map == from) Skills.SkillUsave.BeforeWarp(p, sameMap: from == target); // state.warping / changemap for skill_usave_add (Skills/SkillUsave.cs)
            // pc.cpp:6984-7000: RemoveOnMapWarp / RestartOnMapWarp, before the old map lets the player go (live batch 50 cm)
            if (from != target) Status.StatusMapChange.OnMapWarp(from, p);
            if (p.Map == from && from != target)
            {
                // pc_setpos with state.changemap: party / guild / bg_send_dot_remove (pc.cpp:7014-7016), and
                // unit_remove_map_pc sends them again (unit.cpp:3693-3695), so the members on the old map get two (live
                // batch 41 bg1, batch 43). bg_team_leave (pc.cpp:6980-6981) comes first, so a member leaving the
                // battleground maps sends no bg one here (bg_id is 0 by then).
                Social.Parties.OnRemovedFromMap(from, p);
                Guilds.DotRemove(p);
                if (MapFlags.On(target.Name, MapFlags.Battleground)) Battlegrounds.SendDotRemove(p);
            }
            if (p.Map == from) from.Remove(p, clrtype); // pc_setpos(..., clrtype): CLR_TELEPORT, or CLR_OUTSIGHT for pc_respawn
            else if (p.PendingMap != from) return false;
            p.X = x;
            p.Y = y;
            p.Character.LastMap = target.Name;
            p.PendingMap = target;
            p.ChangeMap = from != target; // pc_setpos: sd->state.changemap (pc.cpp:6951)
            if (from != target) p.PrevMap = from.Name; // sd->state.pmap = sd->m (pc.cpp:6983)
            if (from != target) p.NewCloakSession(); // Remove Cloaked NPCs on map change (pc.cpp:7035-7036)
            Items.ItemUiState.CloseAll(p); // pc_setpos: item windows close (pc.cpp:6959-6964)
            Items.Stylist.Close(p); // pc_setpos: state.stylist_open (pc.cpp:6956)
            Items.InventoryExpansion.Reset(p); // pc_setpos: state.inventory_expansion_confirmation (pc.cpp:6957)
            RoServer.Core.Economy.NpcBarter.WindowsClosed(p); // pc_setpos: state.barter_open / barter_extended_open (pc.cpp:6958-6959)
            // pc.cpp:6980-6981: leaving the battleground maps leaves the team; with the queue system the player is first
            // sent to the entry point and gets this warp's destination after LoadEnd (state.rewarp, Battlegrounds.MapChanged)
            var detoured = from != target && Battlegrounds.MapChanged(p, target.Name, (m, ex, ey) =>
            {
                // the inner pc_setpos: sd->m, x and y are the entry point while bg_team_leave goes on, so its deserter
                // status icon goes to the area there (clif.cpp:516-524, R5-5); the outer pc_setpos puts the target back
                if (Map(m) is { } entry) p.PendingMap = entry;
                p.PrevMap = m; // the outer pc_setpos then sets sd->state.pmap to the entry point's map
                p.X = ex;
                p.Y = ey;
                if (!loading) // the inner pc_setpos of a player still loading only tags the rewarp too
                    p.Send(new RoServer.Protocol.ZcNpcackMapmove { MapName = System.Text.Encoding.ASCII.GetBytes((Map(m)?.ClientName ?? m) + ".gat"), X = (ushort)ex, Y = (ushort)ey });
            }, from);
            (p.X, p.Y, p.PendingMap) = (x, y, target);
            if (detoured || loading) p.Rewarp = true;
            if (!detoured && !loading)
                p.Send(new RoServer.Protocol.ZcNpcackMapmove { MapName = System.Text.Encoding.ASCII.GetBytes(target.ClientName + ".gat"), X = (ushort)x, Y = (ushort)y });
            return true;
        };
        if (inline && from.Actor.IsCurrent) return Task.FromResult(job());
        return post ? from.Actor.Request(job) : from.Actor.Ask(job);
    }
}

/// <summary>Game data read from rAthena at startup (PRD §3.2 #23).</summary>
public sealed class GameData
{
    public required ItemDb Items { get; init; }
    public required IReadOnlyDictionary<string, MapCells> Maps { get; init; }
    public required JobDb Jobs { get; init; }
    public required RefineDb Refine { get; init; }
    public required BattleConfig Battle { get; init; }
    public required Status.StatusCalcPort Status { get; init; }
    public AttrFixDb AttrFix { get; init; } = new();
    public SizeFixDb SizeFix { get; init; } = new();
    /// <summary>conf/char_athena.conf and inter_athena.conf: new characters, deletion, mail days, party share range.</summary>
    public CharConf Char { get; set; } = CharConf.Default;
    /// <summary>ServerConfig's sizes (storage, friends, ...), set when the server starts.</summary>
    public ServerLimits Limits { get; set; } = new();
    public StatPointDb StatPoints { get; init; } = StatPointDb.Formula();
    public LevelPenaltyDb LevelPenalty { get; init; } = LevelPenaltyDb.Empty;
    public MobDb Mobs { get; init; } = new();
    /// <summary>
    /// Every monster spawn line of the NPC files in scripts_main.conf (npc_parse_mob). @reloadnpcfile swaps in a new list
    /// (Spawner.ReloadFile); readers take the reference once.
    /// </summary>
    public IReadOnlyList<SpawnData> Spawns { get => _spawns; init => _spawns = value; }
    private volatile IReadOnlyList<SpawnData> _spawns = [];
    internal void ReplaceSpawns(IReadOnlyList<SpawnData> spawns) => _spawns = spawns;
    /// <summary>db/instance_db.yml (instance.cpp InstanceDatabase), Instances/InstanceDb.cs.</summary>
    public Instances.InstanceDb InstanceDb { get; init; } = new();
    /// <summary>db/quest_db.yml (quest.cpp QuestDatabase), Quests/QuestDb.cs.</summary>
    public RoServer.Core.Quests.QuestDb Quests { get; init; } = new();
    /// <summary>conf/groups.yml (pc_groups.cpp PlayerGroupDatabase), Data/PlayerGroupDb.cs.</summary>
    public PlayerGroupDb Groups { get; init; } = new();
    /// <summary>conf/log_athena.conf: log_commands (World/AtCommandLog.cs).</summary>
    public LogConfig Log { get; init; } = LogConfig.Off;
    /// <summary>db/exp_guild.yml, db/guild_skill_tree.yml and the GD_* skills (Data/GuildDb.cs).</summary>
    public GuildDb Guilds { get; init; } = GuildDb.Empty;
    /// <summary>map_msg.conf (msg_txt); Data/MsgTable.cs.</summary>
    public MsgTable Messages { get; init; } = MsgTable.Empty;
    /// <summary>msg_txt(sd, id): "??" when missing.</summary>
    public string Msg(int id) => Messages.Msg(id);
    /// <summary>db/castle_db.yml (Data/CastleDb.cs).</summary>
    public CastleDb Castles { get; init; } = CastleDb.Empty;
    /// <summary>db/re/job_noenter_map.txt (pc_job_can_entermap).</summary>
    public JobNoEnterMap NoEnterMap { get; init; } = JobNoEnterMap.Empty;
    /// <summary>db/mob_summon.yml: the random monster groups (mob_get_random_id).</summary>
    public MobSummonDb MobSummon { get; init; } = MobSummonDb.Empty;
    /// <summary>db/map_drops.yml: what monsters drop on a map beside their own drops (Data/MapDropDb.cs).</summary>
    public MapDropDb MapDrops { get; init; } = MapDropDb.Empty;
    /// <summary>db/re/mob_skill_db.txt and db/mob_chat_db.yml (Data/MobSkillDb.cs): monster skills and chat lines.</summary>
    public MobSkillDb MobSkills { get; init; } = MobSkillDb.Empty;
    /// <summary>db/abra_db.yml: the Hocus-Pocus skills (Data/AbraDb.cs).</summary>
    public AbraDb Abra { get; init; } = AbraDb.Empty;
    /// <summary>db/magicmushroom_db.yml: what SC_MAGICMUSHROOM casts (Data/MagicMushroomDb.cs).</summary>
    public MagicMushroomDb MagicMushroom { get; init; } = MagicMushroomDb.Empty;
    /// <summary>db/create_arrow_db.yml: what Arrow Crafting makes (Data/CreateArrowDb.cs).</summary>
    public CreateArrowDb CreateArrow { get; init; } = CreateArrowDb.Empty;
    /// <summary>db/re/spellbook_db.yml: the Warlock spell books (Data/SpellbookDb.cs).</summary>
    public SpellbookDb Spellbook { get; init; } = SpellbookDb.Empty;
    /// <summary>db/battleground_db.yml: the battleground queue types (Data/BattlegroundDb.cs, battleground.cpp).</summary>
    public BattlegroundDb Battlegrounds { get; init; } = BattlegroundDb.Empty;
    /// <summary>db/homunculus_db.yml and db/exp_homun.yml (Data/HomunculusDb.cs).</summary>
    public HomunculusDb Homunculi { get; init; } = HomunculusDb.Empty;
    /// <summary>db/mercenary_db.yml (Data/MercenaryDb.cs).</summary>
    public MercenaryDb Mercenaries { get; init; } = MercenaryDb.Empty;
    /// <summary>db/elemental_db.yml (Units/ElementalPort.cs).</summary>
    public ElementalDb Elementals { get; init; } = ElementalDb.Empty;
    /// <summary>ServerConfig.CompanionServerAi: the fallback homunculus / mercenary AI of Units/CompanionAi.cs (off = rathena).</summary>
    public bool CompanionServerAi { get; set; }
    /// <summary>
    /// ServerConfig.MinimapBossMarks: every MVP and boss of a map on its players' minimaps (World/MapInstance.BossMarks.cs,
    /// not rathena). Off here (rathena); the server config turns it on.
    /// </summary>
    public bool MinimapBossMarks { get; set; }
    /// <summary>db/pet_db.yml (pet.cpp PetDatabase), Data/PetDb.cs.</summary>
    public PetDb Pets { get; init; } = new();
    /// <summary>Item windows of M5: enchant, enchant grade, reform, Laphine, roulette, random options (Data/ItemUiDb.cs).</summary>
    public ItemUiDb ItemUi { get; init; } = ItemUiDb.Empty;
    /// <summary>db/item_group_db.yml (itemdb.cpp ItemGroupDatabase, Data/ItemGroupDb.cs): shared by Laphine synthesis, getgroupitem and the like.</summary>
    public ItemGroupDb ItemGroups { get; init; } = ItemGroupDb.Empty;
    /// <summary>db/achievement_db.yml and db/achievement_level_db.yml (Achievements/AchievementDb.cs).</summary>
    public RoServer.Core.Achievements.AchievementDb Achievements { get; init; } = new();
    /// <summary>db/item_cash.yml (Economy/CashShop.cs).</summary>
    public RoServer.Core.Economy.CashShopDb CashShop { get; init; } = new();
    /// <summary>db/re/skill_db.yml (M6-1, skills agent).</summary>
    public SkillDb Skills { get; init; } = new();
    /// <summary>db/re/skill_tree.yml.</summary>
    public SkillTreeDb SkillTree { get; init; } = new();
    /// <summary>db/re/status.yml.</summary>
    public StatusDb StatusChanges { get; init; } = new();
    /// <summary>db/re/produce_db.txt (Data/ProduceDb.cs): Pharmacy, forging, ore refining (Skills/ProduceMix.cs).</summary>
    public ProduceDb Produce { get; init; } = ProduceDb.Empty;
    /// <summary>db/skill_damage_db.txt (Data/SkillDamageDb.cs): battle_skill_damage's per-skill rates (Battle/SkillDamageAdjust.cs).</summary>
    public SkillDamageDb SkillDamage { get; init; } = SkillDamageDb.Empty;
    /// <summary>db/reputation.yml and conf/motd.txt (Data/ReputationDb.cs): ZC_REPUTE_INFO and the login messages.</summary>
    public ReputationDb Reputation { get; init; } = ReputationDb.Empty;
    /// <summary>db/captcha_db.yml (Data/CaptchaDb.cs): the macro detector's images; /macro_register adds to it at run time.</summary>
    public CaptchaDb Captcha { get; init; } = CaptchaDb.Empty;
    /// <summary>db/stylist.yml (Data/StylistDb.cs): the stylist window's options and costs.</summary>
    public StylistDb Stylist { get; init; } = StylistDb.Empty;
    /// <summary>db/map_index.txt (Data/MapIndexDb.cs): mapindex_name2id, what PC_FEEL_* stores.</summary>
    public MapIndexDb MapIndex { get; init; } = MapIndexDb.Empty;
    /// <summary>npc/barters.yml and its imports (Data/BarterDb.cs): the barter shops (Economy/NpcBarter.cs makes their NPCs).</summary>
    /// <summary>barter_db: replaced as a whole by @reloadbarterdb (Economy/NpcBarter.cs Reload), so readers see the old or the new one.</summary>
    public BarterDb Barters { get => Volatile.Read(ref _barters); set => Volatile.Write(ref _barters, value); }
    private BarterDb _barters = BarterDb.Empty;
    /// <summary>Where the data was read from (@reloadbarterdb reads npc/barters.yml again); null for data made in tests.</summary>
    public RathenaPaths? Paths { get; init; }

    /// <param name="ownBattleConf">Battle settings of this server alone (ServerConfig.BattleConf).</param>
    public static GameData Load(RathenaPaths paths, IReadOnlyDictionary<string, string>? ownBattleConf = null)
    {
        var items = ItemDb.Load(paths);
        var jobs = JobDb.Load(paths);
        var refine = RefineDb.Load(paths);
        var battle = BattleConfig.Load(paths, ownBattleConf);
        var weaponTypes = RathenaConstants.WeaponTypes(paths);
        var sizeFix = SizeFixDb.Load(paths, weaponTypes);
        var maps = MapCache.Load(paths);
        var randomOptions = RandomOptionDb.Load(paths);
        var mobs = MobDb.Load(paths, items, battle, randomOptions);
        var spawns = NpcFiles.Spawns(paths, NpcFiles.List(paths), mobs, maps, battle);
        var itemGroups = ItemGroupDb.Load(paths, items, randomOptions);
        var itemUi = ItemUiDb.Load(paths, items, randomOptions, itemGroups);
        var skills = SkillDb.Load(paths, items);
        var statusChanges = StatusDb.Load(paths, skills);
        var pets = PetDb.Load(paths, mobs, items);
        MobAvailDb.Load(paths, mobs, items, pets, jobs, battle, Console.Error.WriteLine); // mob_load 7214: after mob_db and pet_db
        return new GameData
        {
            Paths = paths,
            Items = items,
            Maps = maps,
            Jobs = jobs,
            Refine = refine,
            Battle = battle,
            Status = new Status.StatusCalcPort(jobs, items, refine, battle) { WeaponTypes = weaponTypes, SizeFix = sizeFix, RandomOptions = itemUi.RandomOptions, EnchantGrades = itemUi.EnchantGrades, Statuses = statusChanges },
            AttrFix = AttrFixDb.Load(paths),
            SizeFix = sizeFix,
            Char = CharConf.Load(paths, maps.ContainsKey, id => items.Get(id) is not null, m => Console.Error.WriteLine($"char settings: {m}")),
            StatPoints = StatPointDb.Load(paths, battle),
            LevelPenalty = LevelPenaltyDb.Load(paths),
            Mobs = mobs,
            Spawns = spawns,
            InstanceDb = Instances.InstanceDb.Load(paths, maps),
            Quests = RoServer.Core.Quests.QuestDb.Load(paths, items, mobs, maps),
            Groups = PlayerGroupDb.Load(paths),
            Log = LogConfig.Load(paths),
            Guilds = GuildDb.Load(paths, battle),
            Messages = MsgTable.Load(paths),
            Castles = CastleDb.Load(paths, maps.ContainsKey, mapSize: m => maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null), // guild.cpp:393-424
            NoEnterMap = JobNoEnterMap.Load(paths, jobs, RathenaConstants.Jobs(paths)),
            MobSummon = MobSummonDb.Load(paths, mobs),
            MapDrops = MapDropDb.Load(paths, items, mobs, randomOptions, maps.ContainsKey, Console.Error.WriteLine), // map_drop_db.load (mob.cpp:7216)
            MobSkills = MobSkillDb.Load(paths, mobs, skills, battle),
            Abra = AbraDb.Load(paths, skills),
            MagicMushroom = MagicMushroomDb.Load(paths, skills),
            CreateArrow = CreateArrowDb.Load(paths, items),
            Spellbook = SpellbookDb.Load(paths, skills, items),
            Battlegrounds = BattlegroundDb.Load(paths, RathenaConstants.Jobs(paths), m => maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null), // battleground.cpp:36-405
            Homunculi = HomunculusDb.Load(paths, items, skills),
            Mercenaries = MercenaryDb.Load(paths, skills),
            Elementals = ElementalDb.Load(paths, skills),
            Pets = pets,
            ItemUi = itemUi,
            ItemGroups = itemGroups,
            Achievements = RoServer.Core.Achievements.AchievementDb.Load(paths, items, mobs),
            CashShop = RoServer.Core.Economy.CashShopDb.Load(paths, items, m => Console.Error.WriteLine($"cash shop: {m}")),
            Skills = skills,
            SkillTree = SkillTreeDb.Load(paths, skills, jobs),
            StatusChanges = statusChanges,
            Produce = ProduceDb.Load(paths, items),
            SkillDamage = SkillDamageDb.Load(paths, skills, Console.Error.WriteLine),
            Reputation = ReputationDb.Load(paths),
            Captcha = CaptchaDb.Load(paths), // captcha_db.load (pc.cpp:16131)
            Stylist = StylistDb.Load(paths, items, battle),
            MapIndex = MapIndexDb.Load(paths),
            // barter_db.load (npc.cpp:6348); feature.conf's switches (battle.cpp:8862-8863)
            Barters = BarterDb.Load(paths, items, m => maps.TryGetValue(m, out var c) ? (c.Width, c.Height) : null,
                battle.Get("feature.barter", 1) != 0, battle.Get("feature.barter_extended", 1) != 0, Console.Error.WriteLine),
        };
    }
}
