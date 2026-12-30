// Loads the NPC files at start, places warps, shops and script NPCs on their maps and connects
// the map's "clicked" / "touched" calls to the script runtime (written for ro_server).
// The parts that follow rathena (sprite, shop prices, mapflag lines) cite it inline.
//
// The NPC event actor: scripts without a player (OnInit, OnTimer, clock events, donpcevent, sleep after the
// player went away) run on one MapActor of their own, on the world's clock. Map actors post to it and never
// wait for it (NpcRuntime.cs, "Threads").
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Scripting;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Npcs;

public sealed class NpcSetup
{
    private readonly CancellationTokenSource _stop = new();

    private readonly NpcLoadResult _load;
    private readonly CommandRegistry _commands;
    private readonly ScriptMode _mode;
    private readonly string _rathenaRoot;
    /// <summary>ro_server/data/import when given (R6-3): a relative @loadnpc path is looked up here first.</summary>
    private readonly string? _importRoot;
    private readonly GameWorld _world;
    private readonly IGameApi _api;
    private readonly Action<string> _log;

    private NpcSetup(NpcRuntime runtime, ScriptCheckReport report, IReadOnlyList<NpcDefinition> definitions, int placed, int enabled,
        NpcLoadResult load, CommandRegistry commands, ScriptMode mode, string rathenaRoot, string? importRoot, GameWorld world, IGameApi api,
        Action<string> log)
    {
        (_load, _commands, _mode, _rathenaRoot, _importRoot, _world, _api, _log) = (load, commands, mode, rathenaRoot, importRoot, world, api, log);
        Definitions = definitions;
        Runtime = runtime;
        Report = report;
        Placed = placed;
        EnabledScripts = enabled;
    }

    public NpcRuntime Runtime { get; }
    /// <summary>The script environment the NPCs were parsed with (item scripts share it, GameServer).</summary>
    public ScriptEnvironment Environment => Runtime.Vm.Env;
    /// <summary>The NPC event actor (scripts without a player).</summary>
    public MapActor EventActor { get; private set; } = null!;
    public ScriptCheckReport Report { get; private set; }
    /// <summary>Every parsed NPC line (what ScriptCheck counts).</summary>
    public IReadOnlyList<NpcDefinition> Definitions { get; }
    /// <summary>NPC units put on maps (warps, shops, scripts).</summary>
    public int Placed { get; }
    /// <summary>Script NPCs whose script runs (the rest are on the map but disabled, §6.5).</summary>
    public int EnabledScripts { get; }

    /// <summary>
    /// ScriptCheck.Load + Report, then every placement. Strict mode refuses to start when an NPC uses a
    /// command without an adapter; dev mode places it disabled.
    /// </summary>
    public static NpcSetup Load(string rathenaRoot, string? importRoot, ScriptMode mode, GameWorld world, IGameApi api,
        Func<int, bool> dialogOpen, Action<string> log)
    {
        var load = ScriptCheck.Load(rathenaRoot, importRoot);
        var commands = CommandRegistry.CreateDefault();
        var report = ScriptCheck.Report(load, commands, mode);
        if (!report.Passed)
            throw new InvalidOperationException(
                $"script check failed in {report.Mode} mode: {report.FilesParsed}/{report.FileCount} files parsed, {report.NpcsDisabled} NPCs use commands without an adapter");

        var actor = new MapActor("npc-events", world.Clock) { WaitsOnMaps = true }; // may Ask maps (MapActor.WaitsOnMaps)
        world.AfterNpcEvents = actor.Post; // a kill loop waits for each monster event label (MonsterApiService.KillInTurn)
        var runtime = new NpcRuntime(load.Environment, commands, api, new MapScheduler(world, actor), log);
        runtime.WallClock = world.WallClock; // time(nullptr) and localtime of gettime, gettimetick and the clock events
        InstanceSetup.Connect(world, runtime, load.Maps, log); // InstanceSetup.cs
        var (placed, enabled, _) = Place(NpcPlacements.Build(load, report, log), runtime, world, log);
        ApplyMapflags(load, api, log, world);
        world.NpcScripts = new Scripts(runtime, dialogOpen);
        runtime.Interacted = world.NpcInteracted; // a dynamic NPC's last_interaction (close, end, npc_scriptcont)
        var setup = new NpcSetup(runtime, report, load.Parser.Definitions, placed, enabled, load, commands, mode, rathenaRoot, importRoot, world, api, log)
        {
            EventActor = actor,
        };
        if (world.RunActors) _ = Task.Run(() => actor.RunAsync(setup._stop.Token));
        return setup;
    }

    /// <summary>
    /// npc_event_do_oninit after the server variables are loaded: OnInit on the NPC event actor, then the clock.
    /// Also subscribes the runtime to the player events.
    /// </summary>
    public void Start() => Runtime.Start();

    /// <summary>Puts placements on their maps and registers the script NPCs that run: (placed, enabled, their ex names).</summary>
    private static (int Placed, int Enabled, List<string> Scripts) Place(List<NpcPlacement> placements, NpcRuntime runtime, GameWorld world,
        Action<string> log)
    {
        var placed = 0;
        var enabled = 0;
        var names = new List<string>();
        foreach (var pl in placements)
        {
            var spawn = ToSpawn(pl, world.Data, log);
            if (spawn is null) continue;
            var npc = world.AddNpc(spawn);
            placed++;
            if (pl.Kind == NpcPlacementKind.Script && pl.Enabled && pl.Code is not null)
            {
                runtime.Register(new NpcScriptEntry(npc.Id, pl.ExName, pl.Definition.Name, pl.Code));
                names.Add(pl.ExName);
                enabled++;
            }
        }
        return (placed, enabled, names);
    }

    /// <summary>
    /// ACMD_FUNC(reloadnpcfile) (atcommand.cpp:5403-5427) on the NPC event actor: npc_unloadfile (npc.cpp:6155-6179) takes the
    /// file's NPCs and their duplicates off the maps and out of the runtime, then npc_addsrcfile parses the file again,
    /// npc_read_event_script, and npc_event_doall_path runs OnInit of the file's NPCs (npc.cpp:1342-1361).
    /// Returns (Unloaded, Loaded). The path is used as typed after '\' to '/' (atcommand_normalize_npc_path). A file read
    /// at start is found where it was read; another relative path is looked up under data/import first, then under the
    /// rAthena root (R6-3; rathena reads it relative to its working directory). Any other path, absolute or with "..",
    /// is accepted as rathena does: check_filepath (utils.cpp:182-196) only asks whether it is a file, it does not keep
    /// the path inside a folder (the user's decision of 2026-12-21).
    /// The file's monster spawn lines go too (npc_remove_mob_spawns, npc.cpp:6181-6254) and its new lines are spawned
    /// (Spawner.ReloadFile).
    /// The same runs @loadnpc (ACMD_FUNC(loadnpc), atcommand.cpp:5354-5375: load only) and
    /// @unloadnpcfile (ACMD_FUNC(unloadnpcfile), atcommand.cpp:10367-10385: npc_unloadfile only).
    /// Loading a file still in the source list fails (npc_addsrcfile, npc.cpp:3618-3620). Live batch 46 (mv, item 213):
    /// ro_server had no @loadnpc or @unloadnpcfile.
    /// </summary>
    public Task<(bool Unloaded, bool Loaded)> NpcFileAsync(string path, bool unload, bool load) => EventActor.Ask(() => NpcFile(path, unload, load));

    private (bool Unloaded, bool Loaded) NpcFile(string path, bool unload, bool load)
    {
        var unloaded = false;
        var known = _load.FileList.Files.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        if (unload)
        {
            // npc_unloadfile: npcname_db entries whose path matches, their duplicates (npc_unload_duplicates), then npc_delsrcfile
            var removed = _load.Parser.UnloadFile(path);
            var gone = removed.Select(d => d.ExName).ToHashSet(StringComparer.Ordinal);
            var units = _world.Npcs.All.Where(n => !n.Spawn.Source.StartsWith("content:", StringComparison.Ordinal) && gone.Contains(n.ExName)).ToList();
            foreach (var npc in units)
            {
                Runtime.Unregister(npc.Id); // npc_unload_ev: its events stop
                _world.UnloadNpc(npc);
            }
            unloaded = removed.Count > 0;
            _load.FileList.Remove(known?.Path ?? path);
            if (!load)
            {
                unloaded |= ReloadSpawns(path, []); // npc_remove_mob_spawns
                if (unloaded) _log($"NPC file '{path}' was unloaded.");
                return (unloaded, false);
            }
        }
        else if (_load.FileList.Files.Any(f => f.Path == path))
            return (false, false); // npc_addsrcfile: already in npc_src_files

        // npc_addsrcfile(path, true): check_filepath (is it a file), then npc_parsesrcfile (0 for a missing file or a UTF-8 BOM)
        var full = known?.FullPath ?? Locate(path);
        if (!System.IO.File.Exists(full))
        {
            if (unload) unloaded |= ReloadSpawns(path, []); // npc_unloadfile's npc_remove_mob_spawns, nothing new to spawn
            _log($"npc_addsrcfile: Can't find source file \"{path}\"");
            return (unloaded, false);
        }
        _load.FileList.AddFound(path, full, "atcommand"); // npc_src_files.push_back(name)
        var before = _load.Parser.Definitions.Count;
        var file = _load.Parser.ParseFile(full, path);
        foreach (var e in file.Errors) _log(e);
        if (file.Stopped && file.Definitions == 0 && file.Errors.Any(e => e.Contains("UTF-8 BOM", StringComparison.Ordinal)))
        {
            if (unload) unloaded |= ReloadSpawns(path, []);
            return (unloaded, false); // npc_parsesrcfile returns 0 for a BOM (npc.cpp:5670-5681)
        }
        // npc_parse_mob for the file's monster lines (npc.cpp:5806-5810), after npc_remove_mob_spawns took the old ones
        var d = _world.Data;
        unloaded |= ReloadSpawns(path, NpcFiles.SpawnsInFile(full, path, d.Mobs, d.Maps, d.Battle, _log)) && unload;
        var added = new HashSet<NpcDefinition>(_load.Parser.Definitions.Skip(before), ReferenceEqualityComparer.Instance);

        // the disabled check (§6.5) over the whole load: a new callfunc may reach a function of another file
        Report = ScriptCheck.Report(_load, _commands, _mode);
        var (_, _, scripts) = Place(NpcPlacements.Build(_load, Report, _log, added.Contains), Runtime, _world, _log);
        ApplyMapflags(_load, _api, _log, _world, added.Contains);
        _log($"NPC file '{path}' was {(unload ? "reloaded" : "loaded")}.");
        // npc_event_doall_path(script_config.init_event_name, path): "<exname>::OnInit" of each NPC of the file
        var count = scripts.Sum(name => Runtime.DoEvent($"{name}::OnInit"));
        _log($"Event 'OnInit' executed with '{count}' NPCs.");
        return (unloaded, true);
    }

    /// <summary>A path @loadnpc was given that was not read at start: under data/import when the file is there, else under the rAthena root.</summary>
    private string Locate(string path)
    {
        if (_importRoot is not null && !System.IO.Path.IsPathRooted(path))
        {
            var imported = System.IO.Path.GetFullPath(System.IO.Path.Combine(_importRoot, path));
            if (System.IO.File.Exists(imported)) return imported;
        }
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(_rathenaRoot, path));
    }

    /// <summary>Spawner.ReloadFile; true when rAthena's npc_remove_mob_spawns would have found something.</summary>
    private bool ReloadSpawns(string path, IReadOnlyList<SpawnData> lines)
    {
        var (oldLines, removedMobs, spawned) = Spawner.ReloadFile(_world, path, lines);
        if (oldLines > 0 || removedMobs > 0) _log($"{removedMobs} mobs and {oldLines} spawns were removed.");
        if (spawned > 0) _log($"{spawned} mobs of {lines.Count} spawns were placed.");
        return oldLines > 0 || removedMobs > 0;
    }

    /// <summary>Stops the NPC event actor.</summary>
    public void Stop() => _stop.Cancel();

    /// <summary>
    /// npc_parse_mapflag (src/map/npc.cpp:5240-5330): "map&lt;TAB&gt;mapflag&lt;TAB&gt;name{&lt;TAB&gt;value}". The value is
    /// stored (World.SetMapFlag); "off" removes it. nosave's map and skill_damage's rates have their own formats; the other value formats are left out.
    /// </summary>
    private static void ApplyMapflags(NpcLoadResult load, IGameApi api, Action<string> log, GameWorld world, Func<NpcDefinition, bool>? only = null)
    {
        foreach (var d in load.Parser.Definitions)
        {
            if (d.Kind != NpcKind.Mapflag || d.Map is null || (only is not null && !only(d))) continue;
            if (!load.Environment.TryGetConstant(System.Text.Encoding.Latin1.GetBytes("MF_" + d.W3.ToUpperInvariant()), out var mf))
            {
                log($"npc_parse_mapflag: unrecognized mapflag '{d.W3}' in file '{d.File}', line '{d.Line}'.");
                continue;
            }
            NpcMapflag.Apply(world, api, d.Map, mf, d.W4.Trim(), d.File, d.Line, log); // Core/World/NpcMapflag.cs
        }
    }

    private static NpcSpawn? ToSpawn(NpcPlacement pl, GameData data, Action<string> log)
    {
        // npc_parseview: mobdb_search_aegisname, else JT_INVISIBLE
        var cls = pl.Class ?? data.Mobs.Get(pl.ViewName!)?.Id;
        if (cls is null)
        {
            log($"npc_parseview: Invalid NPC constant '{pl.ViewName}' specified in file '{pl.Definition.File}', line'{pl.Definition.Line}'. Defaulting to INVISIBLE.");
            cls = Npc.InvisibleClass;
        }
        var shop = new List<NpcShopItem>();
        if (pl.Kind == NpcPlacementKind.Shop)
        {
            // npc_parse_shop: unknown items are skipped, a price below 0 is item_db's buy price (0 for a cashshop,
            // which has no buy price in item_db); a marketshop keeps its stock (npc.cpp:4140-4205)
            var i = -1;
            foreach (var (itemId, price) in pl.ShopItems)
            {
                i++;
                if (data.Items.Get(itemId) is not { } item)
                {
                    log($"npc_parse_shop: Invalid sell item in file '{pl.Definition.File}', line '{pl.Definition.Line}' (id '{itemId}').");
                    continue;
                }
                var value = price >= 0 ? price : pl.ShopType == "cashshop" ? 0 : item.Buy;
                shop.Add(new NpcShopItem(itemId, value, i < pl.ShopQty.Count ? pl.ShopQty[i] : -1));
            }
            if (shop.Count == 0)
            {
                log($"npc_parse_shop: Ignoring empty shop in file '{pl.Definition.File}', line '{pl.Definition.Line}'.");
                return null;
            }
        }
        return new NpcSpawn
        {
            Subtype = pl.Kind switch { NpcPlacementKind.Warp => NpcSubtype.Warp, NpcPlacementKind.Shop => NpcSubtype.Shop, _ => NpcSubtype.Script },
            Map = pl.Map, X = pl.X, Y = pl.Y, Dir = pl.Dir, Name = pl.Name, ExName = pl.ExName, Class = cls.Value,
            TouchXs = pl.Xs, TouchYs = pl.Ys, State = pl.State,
            WarpMap = pl.WarpMap, WarpX = pl.WarpX, WarpY = pl.WarpY, TriggerOnHidden = pl.TriggerOnHidden,
            Shop = shop, Discount = pl.Discount,
            ShopType = pl.ShopType switch { "cashshop" => NpcShopType.CashShop, "marketshop" => NpcShopType.MarketShop, _ => NpcShopType.Shop },
            HasOnTouchFirst = pl.Enabled && pl.HasOnTouchFirst, HasOnTouch = pl.Enabled && pl.HasOnTouch,
            HasOnTouchNpc = pl.Enabled && pl.HasOnTouchNpc,
            Source = $"{pl.Definition.File}:{pl.Definition.Line}",
            SourceExName = pl.Definition.Source?.ExName, // npc_parse_duplicate: src_id
        };
    }

    /// <summary>What Core calls when a player clicks or walks into an NPC.</summary>
    private sealed class Scripts(NpcRuntime runtime, Func<int, bool> dialogOpen) : INpcScripts
    {
        public bool IsBusy(int charId) => runtime.IsBusy(charId) || dialogOpen(charId);
        public void Click(int npcId, int charId) => runtime.Click(npcId, charId);
        public void Event(int npcId, int charId, string label) => runtime.Event(npcId, charId, label);
        public bool UnitEvent(int npcId, int unitId, string label) => runtime.UnitEvent(npcId, unitId, label);
        public bool AtCommand(int charId, int groupLevel, string message) => runtime.AtCommand(charId, groupLevel, message);
        public IReadOnlyList<(string Command, int Level, int Level2)> AtCommandBindings() => runtime.AtCommandBindings();
        public int TalkingTo(int charId) => runtime.TalkingTo(charId);
        public void Unloaded(int npcId) => runtime.Unregister(npcId); // npc_unload + npc_read_event_script
        public void Close(int charId) => runtime.Close(charId); // pc_close_npc
    }

    /// <summary>
    /// Runs script work on the map queue of the player (P3): the map the player is on, or comes to. Work for nobody
    /// (charId 0), or for a player who is gone, runs on the NPC event actor; timers are actor timers on the world clock.
    /// </summary>
    private sealed class MapScheduler(GameWorld world, MapActor npc) : IScriptScheduler
    {
        public long NowMs => world.Clock.NowMs;

        public void Post(int charId, Action job)
        {
            var p = charId != 0 ? world.OnlineByChar(charId) : null;
            if (p is null)
            {
                PostNpc(job); // no player (or offline): the script goes on without one, on an actor (review fd9ec6c item 2)
                return;
            }
            var map = p.Map ?? p.PendingMap;
            if (map is null) { After(charId, 50, job); return; } // between maps
            // already on that queue (the answer of a dialog step): go on at once, like npc_scriptcont, so a
            // packet that follows the answer sees the script already moved on
            if (map.Actor.IsCurrent) job();
            else map.Actor.Post(job);
        }

        public void After(int charId, int ms, Action job) => AfterNpc(ms, () => Post(charId, job));

        public void PostNpc(Action job) => npc.Post(job);

        public bool OnNpcActor => npc.IsCurrent;

        public void AfterNpc(int ms, Action job)
        {
            var due = world.Clock.NowMs + Math.Max(ms, 0);
            if (npc.IsCurrent) npc.AddTimer(due, _ => job());
            else npc.Post(() => npc.AddTimer(due, _ => job()));
        }
    }
}
