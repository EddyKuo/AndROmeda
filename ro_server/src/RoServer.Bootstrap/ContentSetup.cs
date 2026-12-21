// Connects the content and plugin host (RoServer.Scripting/ContentHost/PluginHost.cs) to the game world: content NPCs
// become ordinary script NPC units, and their clicks go to the host instead of the rAthena script runtime (PRD §6.6: the
// client cannot tell which kind it talks to). For L2 plugins (code review §5 Wave 3) it also puts their @ commands in
// the group database's command table (Core/Data/PluginCommands.cs), their item use hooks in GameWorld.ItemUseHooks,
// their skill hooks in SkillHooks (PluginSkillImpl.cs) and their map watchers on GameWorld.MapLifecycle.
// Written for ro_server.
using RoServer.Core.Api;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Npcs;
using RoServer.Scripting.ContentHost;
using RoServer.Scripting.Rathena;

namespace RoServer.Bootstrap;

public sealed partial class ContentSetup : IPluginWorld, IDisposable
{
    private const string SourcePrefix = "content:";
    private readonly GameWorld _world;
    private readonly GameApiFacade _api;
    private readonly Dictionary<string, string> _legacy; // unique name -> file:line of the rAthena NPC

    private ContentSetup(GameWorld world, GameApiFacade api, NpcSetup? npcs, Action<string> log, IPluginKeyValues? values)
    {
        _world = world;
        _api = api;
        _legacy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var d in npcs?.Definitions ?? []) // npcname_db: NPC units only (functions and monsters have their own names)
            if (d.ExName.Length > 0 && d.Kind is NpcKind.Script or NpcKind.Duplicate or NpcKind.Warp or NpcKind.Shop)
                _legacy.TryAdd(d.ExName, $"{d.File}:{d.Line}");
        Runtime = new ContentRuntime(api, this, log) { KeyValues = values ?? new MemoryPluginKeyValues() };
    }

    public ContentRuntime Runtime { get; }

    /// <summary>
    /// Loads the content and routes clicks on content NPCs to it. With hot reload the DLLs of contentPath are
    /// loaded and watched; otherwise the RoServer.Content assembly the server was built with. Throws
    /// ContentLoadException when the content is invalid (for example an NPC name an rAthena script also defines).
    /// </summary>
    public static ContentSetup Load(GameWorld world, GameApiFacade api, NpcSetup? npcs, bool hotReload, string contentPath, Action<string> log) =>
        Load(world, api, npcs, content: true, hotReload, contentPath, plugins: null, log);

    /// <summary>
    /// Loads the content (when content is set, as above) and the L2 plugins of plugins.Directory: each sub-folder its own
    /// plugin, a failing one left out and logged (the server keeps running). Throws ContentLoadException only for the
    /// built-in content. values: the plugins' key / value store (IPersistence.PluginValues; in memory when null).
    /// </summary>
    public static ContentSetup Load(GameWorld world, GameApiFacade api, NpcSetup? npcs, bool content, bool hotReload, string contentPath,
        PluginLoad? plugins, Action<string> log, IPluginKeyValues? values = null)
    {
        var setup = Create(world, api, npcs, log, values);
        if (content && hotReload)
        {
            setup.Runtime.LoadFolder(contentPath);
            setup.Runtime.Watch();
        }
        else if (content) setup.Runtime.Load([BuiltInAssembly()], "RoServer.Content");
        if (plugins is not null)
        {
            var failed = setup.Runtime.LoadPluginDirectory(plugins.Directory, plugins.Disabled);
            log($"plugins: {setup.Runtime.Plugins.Count} loaded from {plugins.Directory}, {failed.Count} refused");
            if (plugins.HotReload) setup.Runtime.WatchPlugins();
        }
        world.NpcScripts = new Scripts(setup.Runtime, world.NpcScripts, cid => api.Dialogs.Current(cid) is { Step: not DialogStep.Closed });
        return setup;
    }

    /// <summary>Where the L2 plugins are (ServerConfig.Plugins resolved).</summary>
    public sealed record PluginLoad(string Directory, IReadOnlyList<string> Disabled, bool HotReload);

    /// <summary>A content host on the world that loads nothing and routes no clicks yet (tests).</summary>
    public static ContentSetup Create(GameWorld world, GameApiFacade api, NpcSetup? npcs, Action<string> log, IPluginKeyValues? values = null) =>
        new(world, api, npcs, log, values);

    /// <summary>The RoServer.Content the server was built with. Not touched with hot reload, so a development server never loads that copy.</summary>
    public static System.Reflection.Assembly BuiltInAssembly() => typeof(RoServer.Content.Authoring.ContentNpc).Assembly;

    public void Dispose() => Runtime.Dispose();

    // ---------------------------------------------------------------- IContentWorld

    public string? CheckPlacement(ContentNpcSpec npc)
    {
        if (!_world.Data.Maps.TryGetValue(GameWorld.MapName(npc.Map), out var cells)) return $"unknown map '{npc.Map}'";
        return cells.InBounds(npc.X, npc.Y) ? null : $"({npc.X}, {npc.Y}) is outside {npc.Map} ({cells.Width} x {cells.Height})";
    }

    public string? LegacyNpc(string uniqueName)
    {
        if (_legacy.TryGetValue(uniqueName, out var at)) return at;
        // NPCs made at run time (instances, duplicates) are in the registry; content NPCs are not "legacy"
        return _world.Npcs.ByExName(uniqueName) is { } n && !n.Spawn.Source.StartsWith(SourcePrefix, StringComparison.Ordinal)
            ? n.Spawn.Source : null;
    }

    public int PlaceNpc(ContentNpcSpec npc, byte[] displayName, string uniqueName, string source) =>
        _world.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = GameWorld.MapName(npc.Map), X = npc.X, Y = npc.Y, Dir = npc.Dir,
            Name = displayName, ExName = uniqueName, Class = npc.Sprite,
            Source = source.StartsWith(SourcePrefix, StringComparison.Ordinal) ? source : SourcePrefix + source,
        }).Id;

    public void RemoveNpc(int npcId)
    {
        if (_world.Npcs.Get(npcId) is { } npc) _world.RemoveNpc(npc);
    }

    public void CloseDialog(int charId, int npcId)
    {
        void Close()
        {
            if (_api.Dialogs.Current(charId) is { } s && s.NpcId == npcId) _api.Dialogs.Cancel(charId, CancelReason.Reloaded);
        }
        var map = _world.OnlineByChar(charId) is { } p ? p.Map ?? p.PendingMap : null;
        if (map is null || map.Actor.IsCurrent) Close();
        else if (MapActor.InAnyActor && MapActor.Current is not { WaitsOnMaps: true }) map.Actor.Post(Close); // no cross-actor wait (perf48)
        else map.Actor.Ask(() => { Close(); return 0; }).Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>Clicks on content NPCs go to the content host, everything else to the rAthena runtime.</summary>
    private sealed class Scripts(PluginHost content, INpcScripts? legacy, Func<int, bool> dialogOpen) : INpcScripts
    {
        public bool IsBusy(int charId) => content.IsBusy(charId) || legacy?.IsBusy(charId) == true || dialogOpen(charId);

        public void Click(int npcId, int charId)
        {
            if (content.Owns(npcId)) content.Click(npcId, charId);
            else legacy?.Click(npcId, charId);
        }

        public void Event(int npcId, int charId, string label)
        {
            if (!content.Owns(npcId)) legacy?.Event(npcId, charId, label); // content NPCs have no labels (no OnTouch area)
        }

        public bool UnitEvent(int npcId, int unitId, string label) => !content.Owns(npcId) && legacy?.UnitEvent(npcId, unitId, label) == true;

        public bool AtCommand(int charId, int groupLevel, string message) => legacy?.AtCommand(charId, groupLevel, message) == true;

        public IReadOnlyList<(string Command, int Level, int Level2)> AtCommandBindings() => legacy?.AtCommandBindings() ?? [];

        public int TalkingTo(int charId) => legacy?.TalkingTo(charId) ?? 0;

        /// <summary>npc_unload of any NPC: the rAthena runtime forgets its events, the content host its id (R6-7).</summary>
        public void Unloaded(int npcId)
        {
            content.Unloaded(npcId);
            legacy?.Unloaded(npcId);
        }

        // pc_close_npc: a content click ends through its dialog session (Dialogs.Cancel wakes the handler)
        public void Close(int charId) => legacy?.Close(charId);
    }
}
