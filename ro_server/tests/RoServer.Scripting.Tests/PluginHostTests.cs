// The L2 plugin host (code review §5 Wave 3, docs/9-archive/91-plans/917-plugin-platform-architecture.md §4-5) over a fake
// world: plugins declare commands, item / skill hooks, map watchers and background work; conflicts with rAthena names,
// the server and other plugins are refused before anything starts; a load that fails while starting is rolled back to
// the running version; an unload waits for commands, hook calls and background work, and the plugin's collectible
// context is collected (WeakReference); a plugin folder reloads when its files change.
using System.Runtime.CompilerServices;
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Scripting.Tests;

/// <summary>IPluginWorld over FakeContentWorld: the tables as dictionaries, conflicts like the server's.</summary>
public sealed class FakePluginWorld(FakeDialog dialog) : IPluginWorld
{
    public FakeContentWorld Content { get; } = new(dialog);
    public Dictionary<string, PluginCommandRegistration> Commands { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, Func<ItemUseCall, bool>> ItemHooks { get; } = [];
    public Dictionary<int, SkillHook> SkillHooks { get; } = [];
    public List<(Action<MapUnitEvent>? Entered, Action<MapUnitEvent>? Leaving)> Watchers { get; } = [];
    /// <summary>"rAthena" command names (CheckCommand refuses them).</summary>
    public HashSet<string> BuiltIn { get; } = new(StringComparer.OrdinalIgnoreCase) { "warp", "item" };
    /// <summary>AddItemUseHook throws for these (a failure while a load starts).</summary>
    public HashSet<int> FailItems { get; } = [];

    public string? CheckPlacement(ContentNpcSpec npc) => Content.CheckPlacement(npc);
    public string? LegacyNpc(string uniqueName) => Content.LegacyNpc(uniqueName);
    public int PlaceNpc(ContentNpcSpec npc, byte[] displayName, string uniqueName, string source) => Content.PlaceNpc(npc, displayName, uniqueName, source);
    public void RemoveNpc(int npcId) => Content.RemoveNpc(npcId);
    public void CloseDialog(int charId, int npcId) => Content.CloseDialog(charId, npcId);

    public string? CheckCommand(string name) => BuiltIn.Contains(name) ? $"@{name} is a rAthena command" : null;

    public IDisposable AddCommand(PluginCommandRegistration command)
    {
        lock (Commands)
        {
            if (!Commands.TryAdd(command.Name, command)) throw new InvalidOperationException($"@{command.Name} taken");
        }
        return new Off(() => { lock (Commands) Commands.Remove(command.Name); });
    }

    public string? CheckItemHook(int itemId) => itemId <= 0 ? $"no item {itemId}" : null;

    public IDisposable AddItemUseHook(int itemId, Func<ItemUseCall, bool> hook)
    {
        if (FailItems.Contains(itemId)) throw new InvalidOperationException($"cannot hook item {itemId}");
        lock (ItemHooks)
        {
            if (!ItemHooks.TryAdd(itemId, hook)) throw new InvalidOperationException($"item {itemId} taken");
        }
        return new Off(() => { lock (ItemHooks) ItemHooks.Remove(itemId); });
    }

    public string? CheckSkillHook(int skillId) => skillId <= 0 ? $"no skill {skillId}" : null;

    public IDisposable AddSkillHook(int skillId, SkillHook hook)
    {
        lock (SkillHooks)
        {
            if (!SkillHooks.TryAdd(skillId, hook)) throw new InvalidOperationException($"skill {skillId} taken");
        }
        return new Off(() => { lock (SkillHooks) SkillHooks.Remove(skillId); });
    }

    public IDisposable AddMapListener(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving)
    {
        var w = (entered, leaving);
        lock (Watchers) Watchers.Add(w);
        return new Off(() => { lock (Watchers) Watchers.Remove(w); });
    }

    public Task<CommandResult> Run(string name, string args = "", int charId = NpcTestApi.CharId)
    {
        PluginCommandRegistration c;
        lock (Commands) c = Commands[name];
        var words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return c.Run(new PluginCommand(name, charId, null, words, $"@{name} {args}", new CallContext(Caller.Gm(1, 99), charId)));
    }

    public bool UseItem(int itemId)
    {
        Func<ItemUseCall, bool> h;
        lock (ItemHooks) h = ItemHooks[itemId];
        return h(new ItemUseCall(NpcTestApi.CharId, itemId, "prontera", new CallContext(new Caller(CallerKind.Content), NpcTestApi.CharId)));
    }

    private sealed class Off(Action a) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) a(); }
    }
}

/// <summary>A plugin of this assembly: a command, an item and a skill hook, a map watcher, background work.</summary>
public sealed class EchoPlugin : IRoPlugin
{
    public static int Unloads;
    public static readonly List<string> Seen = [];
    /// <summary>@echo waits for this when set (a command still running during an unload).</summary>
    public static TaskCompletionSource? Hold;
    /// <summary>The item hook blocks on this when set (a hook call still running during an unload).</summary>
    public static ManualResetEventSlim? HookGate;
    public static volatile bool BackgroundStopped;

    public PluginMetadata Meta { get; } = new("echo", new Version(1, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("echo", [99]) { CharGroups = [99] }, async cmd =>
        {
            if (Hold is { } hold) await hold.Task;
            return CommandResult.Done("echo " + string.Join(' ', cmd.Args));
        });
        plugin.HookItemUse(12345, call =>
        {
            HookGate?.Wait();
            lock (Seen) Seen.Add($"item {call.ItemId} by {call.CharId}");
            return true;
        });
        plugin.HookSkill(5, new SkillHook(Before: cast => cast.Level > 5));
        plugin.OnMapUnit(e => { lock (Seen) Seen.Add($"enter {e.Map}"); }, null);
        plugin.Background(async stop =>
        {
            try { await Task.Delay(Timeout.Infinite, stop); }
            finally { BackgroundStopped = true; }
        });
        plugin.Npc(new ContentNpcSpec("Echo#plugin", "prontera", 150, 160, 0, 111), _ => ValueTask.CompletedTask);
    }

    public void Unload() => Interlocked.Increment(ref Unloads);
}

/// <summary>Takes @echo and item 12345 too (a conflict with EchoPlugin).</summary>
public sealed class ClashingPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("clash", new Version(1, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("ECHO", [99]), _ => ValueTask.FromResult(CommandResult.Ok));
        plugin.HookItemUse(12345, _ => false);
        plugin.HookSkill(5, new SkillHook(After: _ => { }));
        plugin.Npc(new ContentNpcSpec("Echo#plugin", "prontera", 151, 160, 0, 111), _ => ValueTask.CompletedTask);
    }

    public void Unload() { }
}

/// <summary>Takes a rAthena command name and an invalid name.</summary>
public sealed class RathenaNamePlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("rathena-name", new Version(1, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("warp", [99]), _ => ValueTask.FromResult(CommandResult.Ok));
        plugin.Command(new CommandSpec("bad name", [99]), _ => ValueTask.FromResult(CommandResult.Ok));
    }

    public void Unload() { }
}

/// <summary>A second version of the echo plugin: hooks item 777 (made to fail while starting) and answers "v2".</summary>
public sealed class EchoV2Plugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("echo", new Version(2, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("echo", [99]), _ => ValueTask.FromResult(CommandResult.Done("v2")));
        plugin.HookItemUse(777, _ => true);
    }

    public void Unload() { }
}

/// <summary>A plugin that only uses its config.json.</summary>
public sealed class ConfiguredPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("configured", new Version(1, 0));

    public void Load(IPluginContext plugin) =>
        plugin.Command(new CommandSpec("hello", [99]), _ => ValueTask.FromResult(CommandResult.Done(plugin.Config.GetValueOrDefault("Greeting", "hi"))));

    public void Unload() { }
}

public sealed class PluginHostTests : IDisposable
{
    private readonly FakeDialog _dialog = new();
    private readonly FakeEvents _events = new();
    private readonly IGameApi _api;
    private readonly FakePluginWorld _world;
    private readonly List<string> _log = [];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ro_plugins_" + Guid.NewGuid().ToString("N")[..8]);

    public PluginHostTests()
    {
        var (game, gf) = FakeGroup.Create<IGameApi>();
        gf.Handlers["get_Dialog"] = _ => _dialog;
        gf.Handlers["get_Events"] = _ => _events;
        _api = game;
        _world = new FakePluginWorld(_dialog);
        EchoPlugin.Hold = null;
        EchoPlugin.HookGate = null;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private PluginHost NewHost(TimeSpan? stopWait = null) =>
        new(_api, _world, m => { lock (_log) _log.Add(m); }) { DebounceMs = 100, StopWait = stopWait ?? TimeSpan.FromSeconds(5) };

    private static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(25);
        Assert.True(condition(), what);
    }

    [Fact]
    public async Task APluginRegistersEverythingAndAnUnloadTakesItAllAway()
    {
        using var host = NewHost();
        var unloads = Volatile.Read(ref EchoPlugin.Unloads);
        EchoPlugin.BackgroundStopped = false;
        host.LoadPluginTypes("echo", [typeof(EchoPlugin)]);

        var cmd = _world.Commands["echo"];
        Assert.Equal([99], cmd.Groups);
        Assert.Equal([99], cmd.CharGroups);
        Assert.Equal(new CommandResult(true, "echo a b"), await _world.Run("echo", "a b"));
        Assert.True(_world.UseItem(12345));
        Assert.True(_world.SkillHooks[5].Before!(new SkillCast(5, 10, 1, 0, 2, 0, 0, "prontera", 0, new CallContext(Caller.System))));
        Assert.False(_world.SkillHooks[5].Before!(new SkillCast(5, 1, 1, 0, 2, 0, 0, "prontera", 0, new CallContext(Caller.System))));
        _world.Watchers.Single().Entered!(new MapUnitEvent("prontera", 1, MapUnitKind.Player, 7));
        lock (EchoPlugin.Seen) Assert.Contains("enter prontera", EchoPlugin.Seen);
        Assert.Equal(["echo"], host.Plugins.Keys);
        Assert.True(host.Owns(host.Npcs["Echo#plugin"]));

        Assert.True(await host.UnloadPluginAsync("echo"));
        Assert.Empty(_world.Commands);
        Assert.Empty(_world.ItemHooks);
        Assert.Empty(_world.SkillHooks);
        Assert.Empty(_world.Watchers);
        Assert.Empty(_world.Content.Placed);
        Assert.Empty(host.Plugins);
        Assert.True(EchoPlugin.BackgroundStopped, "the background work was cancelled and waited for");
        Assert.Equal(unloads + 1, Volatile.Read(ref EchoPlugin.Unloads));
        Assert.False(await host.UnloadPluginAsync("echo"));
    }

    [Fact]
    public void ConflictsWithAnotherPluginAreRefusedAndTheFirstStays()
    {
        using var host = NewHost();
        host.LoadPluginTypes("echo", [typeof(EchoPlugin)]);
        var ex = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("clash", [typeof(ClashingPlugin)]));
        Assert.Contains(ex.Errors, e => e.Contains("command '@ECHO': also registered by plugin echo", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("item use hook 12345: also hooked by plugin echo", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("skill hook 5: also hooked by plugin echo", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("'Echo#plugin' is also defined by plugin echo", StringComparison.Ordinal));
        Assert.Equal(["echo"], host.Plugins.Keys);
        Assert.Single(_world.Commands);
        Assert.Single(_world.Content.Placed);

        // the same conflicts inside one load
        var inOne = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("both", [typeof(ClashingPlugin), typeof(RathenaNamePlugin), typeof(ClashingPlugin)]));
        Assert.Contains(inOne.Errors, e => e.Contains("plugin id 'clash' is also used by", StringComparison.Ordinal));
    }

    [Fact]
    public void RathenaCommandNamesAndBadNamesAreRefused()
    {
        using var host = NewHost();
        var ex = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("rathena", [typeof(RathenaNamePlugin)]));
        Assert.Contains(ex.Errors, e => e.Contains("'@warp': @warp is a rAthena command", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("'@bad name': a command name is", StringComparison.Ordinal));
        Assert.Empty(_world.Commands);
        Assert.Empty(host.Plugins);
    }

    [Fact]
    public void AServerWithoutPluginTablesRefusesPluginDeclarations()
    {
        using var host = new PluginHost(_api, new FakeContentWorld(_dialog));
        var ex = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("echo", [typeof(EchoPlugin)]));
        Assert.Contains(ex.Errors, e => e.Contains("this server takes no plugin commands", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("this server takes no plugin item hooks", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedStartRollsBackToTheRunningVersion()
    {
        using var host = NewHost();
        host.LoadPluginTypes("echo", [typeof(EchoPlugin)]);
        _world.FailItems.Add(777);

        var ex = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("echo", [typeof(EchoV2Plugin)]));
        Assert.Contains("cannot hook item 777", Assert.Single(ex.Errors));

        // v2's command went again, v1 runs again with all of its registrations
        Assert.Equal(new CommandResult(true, "echo x"), await _world.Run("echo", "x"));
        Assert.True(_world.ItemHooks.ContainsKey(12345));
        Assert.False(_world.ItemHooks.ContainsKey(777));
        Assert.True(_world.SkillHooks.ContainsKey(5));
        Assert.Single(_world.Watchers);
        Assert.Equal(new Version(1, 0), host.Plugins["echo"].Single().Version);
        Assert.Contains(_log, l => l.Contains("starting plugin echo failed", StringComparison.Ordinal));

        // a valid second version replaces it
        _world.FailItems.Clear();
        host.LoadPluginTypes("echo", [typeof(EchoV2Plugin)]);
        Assert.Equal(new CommandResult(true, "v2"), await _world.Run("echo"));
        Assert.False(_world.ItemHooks.ContainsKey(12345));
    }

    [Fact]
    public async Task UnloadWaitsForARunningCommandAndRefusesNewOnes()
    {
        using var host = NewHost();
        host.LoadPluginTypes("echo", [typeof(EchoPlugin)]);
        var reg = _world.Commands["echo"];
        EchoPlugin.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = _world.Run("echo", "late");

        var unload = host.UnloadPluginAsync("echo");
        await Until(() => _world.Commands.Count == 0, "no new call reaches it meanwhile");
        await Task.Delay(200);
        Assert.False(unload.IsCompleted, "the unload waits for the command");
        var refused = await reg.Run(new PluginCommand("echo", 1, null, [], "@echo", new CallContext(Caller.Gm(1, 99), 1)));
        Assert.False(refused.Success);

        EchoPlugin.Hold.SetResult();
        Assert.Equal("echo late", (await running).Message);
        Assert.True(await unload.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task UnloadWaitsForAHookCallOnAMapActor()
    {
        using var host = NewHost();
        host.LoadPluginTypes("echo", [typeof(EchoPlugin)]);
        using var gate = new ManualResetEventSlim();
        EchoPlugin.HookGate = gate;
        var hook = _world.ItemHooks[12345];
        var call = Task.Run(() => hook(new ItemUseCall(9, 12345, "prontera", new CallContext(Caller.System, 9))));
        await Task.Delay(100); // the call is inside the hook, waiting on the gate
        Assert.False(call.IsCompleted);

        var unload = host.UnloadPluginAsync("echo");
        await Task.Delay(200);
        Assert.False(unload.IsCompleted, "the unload waits for the hook call");
        gate.Set();
        Assert.True(await call);
        Assert.True(await unload.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(hook(new ItemUseCall(9, 12345, "prontera", new CallContext(Caller.System, 9))), "a retired hook declines");
    }

    [Fact]
    public async Task ConfigJsonGroupsReplaceTheDefaults()
    {
        using var host = NewHost();
        host.LoadPluginTypes("configured", [typeof(ConfiguredPlugin)], new Dictionary<string, string>
        {
            ["Greeting"] = "hello there",
            ["CommandGroups"] = """{"HELLO": [10, 20]}""",
        });
        Assert.Equal([10, 20], _world.Commands["hello"].Groups);
        Assert.Equal("hello there", (await _world.Run("hello")).Message);

        var bad = Assert.Throws<ContentLoadException>(() => host.LoadPluginTypes("configured", [typeof(ConfiguredPlugin)],
            new Dictionary<string, string> { ["CommandGroups"] = "[1, 2]" }));
        Assert.Contains("config.json CommandGroups", Assert.Single(bad.Errors));
        Assert.Equal([10, 20], _world.Commands["hello"].Groups); // the running version stays
    }

    // ------------------------------------------------------------------ plugin folders (a real collectible context)

    private static string SampleDll => Path.Combine(AppContext.BaseDirectory, "RoServer.SamplePlugin.dll");

    private string SampleFolder(string? config = null)
    {
        var folder = Path.Combine(_dir, "sample");
        Directory.CreateDirectory(folder);
        File.Copy(SampleDll, Path.Combine(folder, "RoServer.SamplePlugin.dll"), overwrite: true);
        if (config is not null) File.WriteAllText(Path.Combine(folder, "config.json"), config);
        return folder;
    }

    [Fact]
    public async Task UnloadingAPluginFolderLeavesNothingAlive()
    {
        SampleFolder();
        var host = NewHost();
        Assert.Empty(host.LoadPluginDirectory(_dir));
        Assert.Equal("pong 1", (await _world.Run("sampleping", "1")).Message);
        Assert.True(_world.UseItem(501));
        Assert.True(_world.SkillHooks.ContainsKey(28));
        _events.Publish(new PlayerLogin(1, 2, "x"));

        Assert.True(host.UnloadPlugin("sample"));
        Assert.Empty(_world.Commands);
        Assert.Empty(_world.ItemHooks);
        Assert.Empty(_world.SkillHooks);
        Assert.Empty(_world.Watchers);
        Assert.Empty(_events.Handlers);
        Assert.True(Collected(host.UnloadedContext("sample")), "the plugin's AssemblyLoadContext is collected");
        host.Dispose();
    }

    [Fact]
    public async Task APluginFolderReloadsWhenItsConfigChangesAndABrokenOneIsRefused()
    {
        SampleFolder("""{ "Greeting": "v1" }""");
        // a second plugin folder that fails to load does not stop the others
        var broken = Path.Combine(_dir, "broken");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "Broken.dll"), "not a dll");
        var host = NewHost();
        var reloads = new List<(string Name, IReadOnlyList<string>? Errors)>();
        host.PluginReloaded += (n, e) => { lock (reloads) reloads.Add((n, e)); };

        var failed = host.LoadPluginDirectory(_dir);
        Assert.Equal(["broken"], failed.Keys);
        Assert.Equal(["sample"], host.Plugins.Keys);
        Assert.Equal("v1", (await _world.Run("sampleping")).Message);
        host.WatchPlugins();
        lock (reloads) reloads.Clear();

        File.WriteAllText(Path.Combine(_dir, "sample", "config.json"), """{ "Greeting": "v2" }""");
        await Until(() => { lock (reloads) return reloads.Any(r => r.Name == "sample" && r.Errors is null); }, "the watcher reloads");
        Assert.Equal("v2", (await _world.Run("sampleping")).Message);
        Assert.True(Collected(host.UnloadedContext("sample")), "the replaced context is collected");

        // a version that fails in Load is refused and v2 keeps running
        lock (reloads) reloads.Clear();
        File.WriteAllText(Path.Combine(_dir, "sample", "config.json"), """{ "Greeting": "v3", "FailLoad": "true" }""");
        await Until(() => { lock (reloads) return reloads.Any(r => r.Name == "sample" && r.Errors is not null); }, "the broken version is refused");
        Assert.Equal("v2", (await _world.Run("sampleping")).Message);

        // deleting the DLL unloads the plugin. PluginReloaded comes once the unload is done: the folder leaves Plugins
        // first and its commands go after that (UnloadPlugin), so Plugins.Count == 0 alone could be seen in between.
        lock (reloads) reloads.Clear();
        File.Delete(Path.Combine(_dir, "sample", "RoServer.SamplePlugin.dll"));
        await Until(() => { lock (reloads) return reloads.Any(r => r.Name == "sample" && r.Errors is null); }, "the plugin goes with its DLL");
        Assert.Empty(host.Plugins);
        Assert.Empty(_world.Commands);
        host.Dispose();
    }

    [Fact]
    public async Task UnloadWaitsForACommandOfAPluginFolder()
    {
        SampleFolder("""{ "CommandDelayMs": 400 }""");
        using var host = NewHost();
        host.LoadPluginDirectory(_dir);
        var running = _world.Run("sampleping");
        await Task.Delay(50);
        var unload = host.UnloadPluginAsync("sample");
        await Task.Delay(150);
        Assert.False(unload.IsCompleted, "the unload waits for the command");
        Assert.Equal("pong", (await running).Message);
        Assert.True(await unload.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void ADisabledFolderIsNotLoaded()
    {
        SampleFolder();
        using var host = NewHost();
        Assert.Empty(host.LoadPluginDirectory(_dir, ["Sample"]));
        Assert.Empty(host.Plugins);
        Assert.Empty(_world.Commands);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Collected(WeakReference? weak)
    {
        for (var i = 0; i < 20 && weak?.IsAlive == true; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return weak is { IsAlive: false };
    }
}
