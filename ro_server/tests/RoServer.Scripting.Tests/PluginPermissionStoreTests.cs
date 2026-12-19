// Game API 0.55 in the plugin host (917-plugin-platform-architecture.md §11): a plugin's Game API calls run as
// CallerKind.Plugin with its id and declaration, whatever caller it passes; config.json "Permissions" replaces the
// declaration and is checked when the plugin loads; IPluginContext.Store keeps values in the host, so they outlive a
// reload and an unload.
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Scripting.Tests;

/// <summary>Passes a System caller of its own: the host must not let it through.</summary>
public sealed class ForgingPlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("forging", new Version(1, 0)) { Permissions = ["Player.Get"] };

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("forge", [99]), cmd =>
            ValueTask.FromResult(CommandResult.Done(plugin.Api.Player.Get(new CallContext(Caller.System, 5), 5).Code.ToString())));
        plugin.HookItemUse(700, call => plugin.Api.Player.Get(call.Context, call.CharId).Ok);
    }

    public void Unload() { }
}

public sealed class PluginPermissionStoreTests : IDisposable
{
    private readonly FakeDialog _dialog = new();
    private readonly IGameApi _api;
    private readonly FakePluginWorld _world;
    private readonly List<Caller> _callers = [];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ro_plugins_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly MemoryPluginKeyValues _values = new();

    public PluginPermissionStoreTests()
    {
        var (game, gf) = FakeGroup.Create<IGameApi>();
        var (player, pf) = FakeGroup.Create<IPlayerApi>();
        pf.Handlers["Get"] = args =>
        {
            lock (_callers) _callers.Add(((CallContext)args[0]!).Caller);
            return (ApiResult<PlayerInfo>)ResultCode.NotFound;
        };
        gf.Handlers["get_Dialog"] = _ => _dialog;
        gf.Handlers["get_Events"] = _ => new FakeEvents();
        gf.Handlers["get_Player"] = _ => player;
        _api = game;
        _world = new FakePluginWorld(_dialog);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private PluginHost NewHost() => new(_api, _world, _ => { }) { KeyValues = _values, StopWait = TimeSpan.FromSeconds(5) };

    private void SampleFolder(string config)
    {
        var folder = Path.Combine(_dir, "sample");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "RoServer.SamplePlugin.dll"), Path.Combine(folder, "RoServer.SamplePlugin.dll"), overwrite: true);
        File.WriteAllText(Path.Combine(folder, "config.json"), config);
    }

    private Caller LastCaller()
    {
        lock (_callers) return _callers[^1];
    }

    [Fact]
    public async Task APluginCallsAsItselfWithTheGmWhoTypedTheCommand()
    {
        SampleFolder("{}");
        using var host = NewHost();
        Assert.Empty(host.LoadPluginDirectory(_dir));
        Assert.Equal("NotFound", (await _world.Run("samplecall", "get 5")).Message);
        var c = LastCaller();
        Assert.Equal((CallerKind.Plugin, "sample", 99, 1), (c.Kind, c.PluginId, c.GmLevel, c.AccountId));
        Assert.Equal(["Player.Get"], c.PluginGrants); // SamplePlugin's Meta.Permissions

        // config.json replaces the declaration
        SampleFolder("""{ "Permissions": ["Player", "Inventory.Give"] }""");
        Assert.Null(host.ReloadPlugin("sample"));
        await _world.Run("samplecall", "get 5");
        Assert.Equal(["Player", "Inventory.Give"], LastCaller().PluginGrants);
    }

    [Fact]
    public void AnUnknownDeclarationIsRefusedAndTheRunningVersionStays()
    {
        SampleFolder("{}");
        using var host = NewHost();
        host.LoadPluginDirectory(_dir);
        SampleFolder("""{ "Permissions": ["Nothing.Get"] }""");
        var errors = host.ReloadPlugin("sample");
        Assert.NotNull(errors);
        Assert.Contains(errors, e => e.Contains("no Game API group 'Nothing'", StringComparison.Ordinal));
        Assert.Equal(["sample"], host.Plugins.Keys);
    }

    [Fact]
    public async Task ACallerThePluginMadeItselfIsReplaced()
    {
        using var host = NewHost();
        host.LoadPluginTypes("forging", [typeof(ForgingPlugin)]);
        Assert.Equal("NotFound", (await _world.Run("forge")).Message);
        Assert.Equal((CallerKind.Plugin, "forging", 0), (LastCaller().Kind, LastCaller().PluginId, LastCaller().GmLevel));
        // a hook's context is the plugin's too (the world hands it a content caller)
        _world.ItemHooks[700](new ItemUseCall(NpcTestApi.CharId, 700, "prontera", new CallContext(new Caller(CallerKind.Content), NpcTestApi.CharId)));
        Assert.Equal((CallerKind.Plugin, "forging"), (LastCaller().Kind, LastCaller().PluginId));
    }

    [Fact]
    public async Task StoredValuesOutliveAReloadAndAnUnload()
    {
        SampleFolder("{}");
        using var host = NewHost();
        host.LoadPluginDirectory(_dir);
        Assert.True((await _world.Run("samplekv", """set greeting {"text": "hi"}""")).Success);
        Assert.False((await _world.Run("samplekv", "set bad {not json")).Success);

        SampleFolder("""{ "Greeting": "v2" }""");
        Assert.Null(host.ReloadPlugin("sample"));
        Assert.Equal("""{"text": "hi"}""", (await _world.Run("samplekv", "get greeting")).Message);

        Assert.True(host.UnloadPlugin("sample"));
        Assert.Null(host.ReloadPlugin("sample"));
        Assert.Equal("""{"text": "hi"}""", (await _world.Run("samplekv", "get greeting")).Message);
        Assert.Equal("(none)", (await _world.Run("samplekv", "get other")).Message);
        Assert.Equal("""{"text": "hi"}""", await _values.GetAsync("SAMPLE", PluginStoreScope.Server, 0, "greeting")); // ids without case
    }

    [Fact]
    public async Task TheStoreChecksKeysOwnersAndValues()
    {
        var store = new PluginStore(_values, "p");
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Server, 0, "", "1"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Server, 0, new string('k', 65), "1"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Server, 3, "k", "1"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Character, 0, "k", "1"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Account, 2, "k", "{"));
        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync(PluginStoreScope.Account, 2, "k", $"\"{new string('x', 65_536)}\""));

        await store.SetAsync(PluginStoreScope.Character, 150001, "b", "2");
        await store.SetAsync(PluginStoreScope.Character, 150001, "a", "[1]");
        await store.SetAsync(PluginStoreScope.Character, 150002, "a", "3");
        Assert.Equal(["a", "b"], (await store.ListAsync(PluginStoreScope.Character, 150001)).Select(kv => kv.Key));
        Assert.Null(await new PluginStore(_values, "other").GetAsync(PluginStoreScope.Character, 150001, "a")); // per plugin
        _values.DeleteCharacter(150001);
        Assert.Empty(await store.ListAsync(PluginStoreScope.Character, 150001));
        Assert.Equal("3", await store.GetAsync(PluginStoreScope.Character, 150002, "a"));
        Assert.True(await store.DeleteAsync(PluginStoreScope.Character, 150002, "a"));
        Assert.False(await store.DeleteAsync(PluginStoreScope.Character, 150002, "a"));
    }
}
