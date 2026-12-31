// Wires the three listeners to their handlers and owns the shared state. Built by CreateAsync (code review §4.3 axis A
// item 1): the start-up reads (clans, fame lists, '$' variables, NPC market and barter stock, castles, the NPCs' OnInit)
// are awaited, nothing blocks a thread on them and nothing runs on unobserved.
using RoServer.Core;
using RoServer.Core.Api;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using RoServer.Npcs;
using RoServer.Scripting;

namespace RoServer.Bootstrap;

public sealed class GameServer : IAsyncDisposable
{
    private readonly RoServer.Scripting.Rathena.ScriptEnvironment _itemEnv;
    private readonly AchievementScriptRunner _achievementScripts;

    /// <summary>
    /// Builds and starts a server (the ports open in RunAsync). persistence: the storage (RoServer.Modules.Persistence's
    /// PostgresPersistence); gm: the GM commands for the world and the Game API (RoServer.Modules.Gm's GmModule.Create);
    /// network: the login, char and map ports (RoServer.Modules.Network's ServerNetwork.Create).
    /// </summary>
    public static async Task<GameServer> CreateAsync(ServerConfig config, GameData data, IPersistence persistence,
        Func<GameWorld, IGameApi, IGmCommands> gm, Func<GameServer, IServerNetwork> network)
    {
        var server = new GameServer(config, data, persistence);
        try { await server.InitAsync(config, data, persistence, gm, network); }
        catch
        {
            // R7-5: what the start had begun (the world's actors, the NPC event actor, the content) is stopped
            try { await server.DisposeAsync(); }
            catch (Exception ex) { Console.Error.WriteLine($"stop after a failed start: {ex}"); }
            throw;
        }
        return server;
    }

    private GameServer(ServerConfig config, GameData data, IPersistence persistence)
    {
        Config = config;
        Persistence = persistence;
        Accounts = persistence.Accounts;
        Chars = persistence.Chars;
        Players = persistence.Players;
        World = new GameWorld(data, new SystemClock());
        data.CompanionServerAi = config.CompanionServerAi; // the fallback companion AI (Core/Units/CompanionAi.cs)
        data.Limits = config.Limits;
        data.MinimapBossMarks = config.MinimapBossMarks; // map-wide boss marks (Core/World/MapInstance.BossMarks.cs)
        // the homunculus and mercenary a load attaches; trade, storage and NPC shop changes: one transaction each (PRD
        // §3.2 #8); cart, vending, buying store, mail; guilds (M4) with their storage and castles; parties and friends;
        // marketshop and barter stock; family (M5) and the fame lists (IPersistence.Attach)
        persistence.Attach(World);
        Api = new GameApiFacade(World, new DialogPackets(World));
        Api.Bus.SubscriberFailed += (e, ex) => Console.Error.WriteLine($"event {e.GetType().Name}: subscriber failed: {ex}");
        // Item scripts (M2-2): status_calc_pc and pc_useitem run them through the script layer.
        _itemEnv = RoServer.Scripting.Rathena.ScriptEnvironment.Load(config.Resolve(config.RathenaPath), ImportRoot(config));
        // RandomOptionDatabase::loadingFinished: RDMOPT_<Option> constants (item scripts and random option scripts)
        foreach (var (name, value) in data.ItemUi.RandomOptions.Constants) _itemEnv.SetConstant(name, value, null, false, false);
        ItemScripts = new ItemScriptBridge(
            new ItemScriptRunner(_itemEnv, Api)
            {
                Log = m => Console.Error.WriteLine($"item script: {m}"),
            }, data);
        data.Status.Scripts = ItemScripts;
        _achievementScripts = new AchievementScriptRunner(_itemEnv, Api)
        {
            Log = m => Console.Error.WriteLine($"achievement script: {m}"),
        };
    }

    private async Task InitAsync(ServerConfig config, GameData data, IPersistence persistence, Func<GameWorld, IGameApi, IGmCommands> gm,
        Func<GameServer, IServerNetwork> network)
    {
        // Achievements, cash shop, bank, clans, marriage (M5): M5Setup.cs; the clans, then char_read_fame_list at start
        // (chrif_recvfamelist): the Blacksmith, Alchemist and Taekwon top 10 (Core/Social/FameLists.cs)
        World.Fame.Log = ex => Console.Error.WriteLine($"fame list: {ex.Message}");
        await persistence.LoadWorldAsync(World);
        M5 = M5Setup.Connect(World, Api, _achievementScripts);
        Gm = gm(World, Api); // the GM commands and the @ / # part of chat (RoServer.Modules.Gm)
        // script atcommand (is_atcommand type 0): the reply lines go to the attached player like clif_displaymessage
        Api.AtCommandRunner = async (caller, charId, text) =>
        {
            // is_atcommand type 0: IDLE_ATCOMMAND on the attached player too (atcommand.cpp:12026-12027)
            if (World.OnlineByChar(charId) is { } idle) Core.Units.PlayerIdle.Touch(idle, Core.Units.PlayerIdle.AtCommand, World.Data.Battle);
            var r = await Gm.RunAsync(caller, charId, text);
            if (World.OnlineByChar(charId) is { } p)
                foreach (var line in r.Message.Split('\n'))
                    if (line.Length > 0) Core.World.EnterSequence.DisplayMessage(p, line);
            if (r.Ok) Core.World.AtCommandLog.WriteScriptCommand(World, caller, charId, text);
            return r.Ok;
        };
        Network = network(this); // the login, char and map servers (RoServer.Modules.Network); the map server's save hook
        if (config.LoadNpcs)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            Npcs = NpcSetup.Load(config.Resolve(config.RathenaPath), config.Resolve("data/import"), ParseScriptMode(config.ScriptMode),
                World, Api, cid => Api.Dialogs.Current(cid) is { Step: not DialogStep.Closed }, msg => NpcLog(msg));
            Gm.NpcFile = Npcs.NpcFileAsync; // @reloadnpcfile, @loadnpc, @unloadnpcfile
            // barter_db.load after npc_loadsrcfiles (npc.cpp:6346-6348): the barter NPCs, floating or on their maps
            var barters = RoServer.Core.Economy.NpcBarter.CreateNpcs(World, msg => NpcLog(msg));
            Console.WriteLine($"barters: {barters.Count} shops ({barters.Count(n => n.Spawn.Barter!.Extended)} extended)");
            Console.WriteLine($"npcs: {Npcs.Placed} placed, {Npcs.EnabledScripts} scripts enabled ({Npcs.Report.NpcsDisabled} disabled, {Npcs.Report.Mode} mode) in {started.ElapsedMilliseconds} ms");
            // One per-character variable state for item and NPC scripts (map_session_data's regs): item scripts use
            // the NPC environment's string table from now on, with the same RDMOPT_ constants.
            foreach (var (name, value) in data.ItemUi.RandomOptions.Constants) Npcs.Environment.SetConstant(name, value, null, false, false);
            ItemScripts.Runner.Share(Npcs.Environment, Npcs.Runtime.Vars, Npcs.Runtime);
        }
        // Script variables (PRD §5.4): char / account variables with the character save, '$' variables on their own.
        ScriptVars = persistence.ScriptVariables(Npcs?.Runtime.Vars ?? (RoServer.Scripting.Runtime.ScriptVariables)ItemScripts.Runner.Variables,
            m => Console.Error.WriteLine($"script variables: {m}"));
        World.CharVariables = new CharVariablesBridge(ScriptVars.Vars); // roulette points (Items/Roulette.cs)
        World.Variables = new VariableStoreBridge(ScriptVars.Vars); // IGameApi.Variables (PRD §5.4)
        // achievement conditions and rewards: the same string table and variable stores (ARGn, #CASHPOINTS) as NPC scripts
        _achievementScripts.Share(Npcs?.Environment ?? _itemEnv, ScriptVars.Vars, ItemScripts.Runner.Gate);
        if (Npcs is not null)
        {
            await ScriptVars.LoadServerAsync(); // script_load_mapreg, before OnInit
            // npc_market_fromsql + npc_market_checkall (npc.cpp:6338-6354): stock kept in table market, before OnInit
            await RoServer.Core.Economy.NpcMarket.StartAsync(World, msg => NpcLog(msg));
            // BarterDatabase::loadingFinished: the stock kept in table barter (npc.cpp:844-871), before OnInit
            await RoServer.Core.Economy.NpcBarter.StartAsync(World);
            Npcs.Start(); // npc_event_do_oninit, the clock, the player events
            World.Guilds.NpcEvent = Npcs.Runtime.DoEvent; // castle and WoE events (Core/Social/GuildService.Castles.cs)
        }
        World.Battlegrounds.Warn = msg => Console.Error.WriteLine(msg); // battleground / waiting room warnings (Core/Battle/Battlegrounds.cs)
        // guild_castle_map_init: castle rows and their guilds, then OnAgitInit(2|3) (after OnInit on the NPC event actor).
        // Awaited: the castles are known before the ports open (before Wave 1 it ran on unobserved).
        await World.Guilds.InitCastlesAsync();
        // New content (PRD §6.6) after the rAthena NPCs, so a name both define fails here (ContentLoadException). It waits
        // for their OnInit too: an NPC registered before an OnInit unloadnpc would be swapped into the freed slot of
        // map_data.npc[] (NpcRegistry.Layout) and move the rAthena NPCs of @mapinfo 2 (local batch 39).
        // L2 plugins (code review §5 Wave 3) load with it, from config.Plugins.Directory when that folder exists: with no
        // plugin folder nothing changes.
        var pluginDir = config.Resolve(config.Plugins.Directory);
        var plugins = config.Plugins.Enabled && (System.IO.Directory.Exists(pluginDir) || config.Plugins.HotReload)
            ? new ContentSetup.PluginLoad(pluginDir, config.Plugins.Disabled, config.Plugins.HotReload)
            : null;
        if ((config.ContentEnabled || plugins is not null) && Npcs is not null) await Npcs.Runtime.Initialized;
        if (config.ContentEnabled || plugins is not null)
            Content = ContentSetup.Load(World, Api, Npcs, config.ContentEnabled, config.ContentHotReload, config.Resolve(config.ContentPath),
                plugins, msg => Console.Error.WriteLine(msg), persistence.PluginValues);
        Gm.Plugins = Content; // @plugins, @loadplugin, @reloadplugin, @unloadplugin
    }

    /// <summary>Packets of every connection for the MCP packet_stream / trace_export (kept only while a tool has it on).</summary>
    public PacketTrace Packets { get; } = new();

    /// <summary>The C# content (RoServer.Content) and the L2 plugins; null when config.ContentEnabled is off and no plugins load.</summary>
    public ContentSetup? Content { get; private set; }
    /// <summary>Achievement events and scripts (M5Setup.cs).</summary>
    public M5Setup M5 { get; private set; } = null!;

    public ServerConfig Config { get; }
    /// <summary>The storage the server was built with.</summary>
    public IPersistence Persistence { get; }
    public ItemScriptBridge ItemScripts { get; }
    public IAccountStore Accounts { get; }
    public ICharStore Chars { get; }
    public IPlayerStore Players { get; }
    public GameWorld World { get; }
    public GameApiFacade Api { get; }
    public IGmCommands Gm { get; private set; } = null!;
    /// <summary>The login, char and map ports (IServerNetwork).</summary>
    public IServerNetwork Network { get; private set; } = null!;
    /// <summary>The NPC files and their runtime; null when config.LoadNpcs is off.</summary>
    public NpcSetup? Npcs { get; private set; }
    /// <summary>Script variables in the database (IPersistence.ScriptVariables).</summary>
    public IScriptVarStore ScriptVars { get; private set; } = null!;

    /// <summary>ro_server/data/import (PRD §3.2 #30) when it exists: db/const.yml there adds script constants.</summary>
    private static string? ImportRoot(ServerConfig config) => Directory.Exists(config.Resolve("data/import")) ? config.Resolve("data/import") : null;

    /// <summary>script_autosave_mapreg (mapreg.cpp:273-278): the '$' variables every autosave interval, when they changed.</summary>
    private async Task MapregSaveAsync(TimeSpan every, CancellationToken stop)
    {
        if (Npcs is null) return;
        try
        {
            using var timer = new PeriodicTimer(every);
            while (await timer.WaitForNextTickAsync(stop))
            {
                try { await ScriptVars.SaveServerAsync(); }
                catch (Exception ex) { Console.Error.WriteLine($"server variables: save failed: {ex.Message}"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    public static Scripting.ScriptMode ParseScriptMode(string mode) =>
        mode.Equals("strict", StringComparison.OrdinalIgnoreCase) ? Scripting.ScriptMode.Strict : Scripting.ScriptMode.Dev;

    /// <summary>Script warnings: only errors at run time are printed (load warnings are in --script-check).</summary>
    private void NpcLog(string message)
    {
        if (Npcs is null) return; // loading: thousands of parser warnings, see the report
        Console.Error.WriteLine($"npc: {message}");
    }

    public async Task RunAsync(CancellationToken stop)
    {
        try
        {
            // npc_event_do_oninit runs in do_init, before rathena reads any socket (map.cpp:5452): no player sees an NPC
            // that OnInit unloads (the Rebellion shops of Barter_Init, the mailboxes of RodexMailBoxInit)
            if (Npcs is not null) await Npcs.Runtime.Initialized.WaitAsync(stop);
            await Network.RestoreAutotradersAsync(); // the stored autotrade shops and buying stores, before players can come in
            // R7-4: one part failing (a port taken) stops the others and its exception comes out here. R7-3: the network
            // part returns only after its connections were closed and their handlers (the logout saves) ran.
            await RequiredTasks.RunAsync(stop,
                Network.RunAsync, // the three listeners, autosave, ZC_PING_LIVE, auth_db_cleanup
                ct => MapregSaveAsync(TimeSpan.FromSeconds(Config.AutosaveSeconds), ct),
                World.Guilds.RunTimersAsync, // guild_send_xy_timer, guild_payexp_timer
                ct => Core.Items.Mail.RunTimerAsync(World, ct)); // mail_return_timer, mail_delete_timer
        }
        finally
        {
            await StopAsync();
        }
    }

    private int _stopped;

    /// <summary>
    /// The stop after RunAsync (its finally), or after a start that failed (CreateAsync, the host's cleanup: R7-5): the
    /// final saves, then the NPCs, instances, the content, the background write queues and the world. Runs once.
    /// </summary>
    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0) return;
        // A clean stop saves everyone first (§3.2 #8); a killed process loses at most one autosave interval. Who is
        // still online here is an autotrader or a player whose connection did not close in time; a cross-map trade
        // still deciding is waited for (waitForTrades), so its outcome is saved too.
        if (Network is not null) // null when the start failed before the ports were built
        {
            try { await Network.SaveAllAsync(waitForTrades: true).WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (Exception ex) { Console.Error.WriteLine($"save on stop: {ex.Message}"); }
            // R9-3: who is leaving is on no map, so the save above skipped it: an offline vendor that was kicked or whose
            // time is over has no connection that waited for its last save, and its shop would open again at the next
            // start. After the save (one that leaves meanwhile counts too), and before what a leave needs or fills: the
            // maps, the logout events of the NPCs, the '$' variables, the guild and party queues. One that leaves after
            // this is stored as the save above left it, as if the stop had come a moment earlier. 30 s: the retries of a
            // logout save alone take 15 s.
            await DrainAsync("logout save", Network.FlushAsync(), seconds: 30);
        }
        if (ScriptVars is not null)
            try { await ScriptVars.SaveServerAsync().WaitAsync(TimeSpan.FromSeconds(10)); } // script_save_mapreg on do_final
            catch (Exception ex) { Console.Error.WriteLine($"server variables on stop: {ex.Message}"); }
        Npcs?.Stop();
        // do_final_instance (map.cpp:5055, instance.cpp:1317-1321): after the players were saved and the NPC
        // scripts were unloaded (do_final_npc / do_final_script run first), so no OnInstanceDestroy runs.
        World.Instances.Scripts = null;
        World.Instances.DestroyAll();
        try { Content?.Dispose(); }
        catch (Exception ex) { Console.Error.WriteLine($"content on stop: {ex.Message}"); }
        World.Guilds.PayExpTimer(); // the exp cache, then the pending guild writes
        // Every background write queue, after what may queue a write has stopped (the connections, the NPC scripts, the
        // content and the plugins): code review R8-2, R9-3. A purchase is committed with the player at once, the shop's
        // stock goes through its queue.
        await Task.WhenAll(
            DrainAsync("guild", World.Guilds.FlushAsync()),
            DrainAsync("party and friend", World.Social.Flush()),
            DrainAsync("market stock", Core.Economy.NpcMarket.FlushAsync(World)),
            DrainAsync("barter stock", Core.Economy.NpcBarter.FlushAsync(World)),
            DrainAsync("command log", Core.World.AtCommandLog.FlushAsync(World)));
        World.Stop();
    }

    /// <summary>Waits a limited time for a write queue and reports the writes it lost (R9-2) or did not get to.</summary>
    private static async Task DrainAsync(string what, Task<long> drain, int seconds = 10)
    {
        try
        {
            if (await drain.WaitAsync(TimeSpan.FromSeconds(seconds)) is > 0 and var lost)
                Console.Error.WriteLine($"stop: {lost} {what} write(s) failed since the start (see the log above)");
        }
        catch (TimeoutException) { Console.Error.WriteLine($"stop: {what} writes not finished after {seconds} s"); }
    }
}
