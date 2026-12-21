// The content host (PRD §3.2 #22, #31, §6.6) over fake Game API groups: loading, name checks,
// clicks through a dialog session, event and timer lifetime, and hot reload of a content folder
// (a copy of RoServer.Content.dll in a temporary directory).
using System.Runtime.CompilerServices;
using RoServer.Content.Npcs;
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Scripting.Tests;

/// <summary>What the content host asked of the world.</summary>
public sealed class FakeContentWorld(FakeDialog dialog) : IContentWorld
{
    private int _next = 110_000_100;
    public Dictionary<string, string> Legacy { get; } = new(StringComparer.Ordinal);
    public Dictionary<int, ContentNpcSpec> Placed { get; } = [];
    public List<int> Removed { get; } = [];
    public List<(int CharId, int NpcId)> Closed { get; } = [];
    /// <summary>PlaceNpc throws for these unique names (a failure while the content starts).</summary>
    public HashSet<string> FailPlace { get; } = new(StringComparer.Ordinal);

    public string? CheckPlacement(ContentNpcSpec npc) => npc.Map is "prontera" or "verus04" or "job4_bio" ? null : $"unknown map '{npc.Map}'";
    public string? LegacyNpc(string uniqueName) => Legacy.GetValueOrDefault(uniqueName);

    public int PlaceNpc(ContentNpcSpec npc, byte[] displayName, string uniqueName, string source)
    {
        if (FailPlace.Contains(uniqueName)) throw new InvalidOperationException($"cannot place {uniqueName}");
        lock (Placed) Placed[++_next] = npc;
        return _next;
    }

    public void RemoveNpc(int npcId)
    {
        lock (Placed) { Placed.Remove(npcId); Removed.Add(npcId); }
    }

    public void CloseDialog(int charId, int npcId)
    {
        Closed.Add((charId, npcId));
        dialog.CancelMenu(); // DialogSessions.Cancel: the window is cleared, the waiting step gets Cancelled
    }
}

public sealed class FakeEvents : IGameEvents
{
    public List<Delegate> Handlers { get; } = [];

    public IDisposable Subscribe<T>(Action<T> handler) where T : GameEvent
    {
        lock (Handlers) Handlers.Add(handler);
        return new Off(() => { lock (Handlers) Handlers.Remove(handler); });
    }

    public void Publish<T>(T e) where T : GameEvent
    {
        Delegate[] hs;
        lock (Handlers) hs = [.. Handlers];
        foreach (var h in hs.OfType<Action<T>>()) h(e);
    }

    private sealed class Off(Action a) : IDisposable { public void Dispose() => a(); }
}

/// <summary>A module of this test assembly: one NPC, one event handler, one fast timer.</summary>
public sealed class TickingModule : IContentModule
{
    public static int Ticks;
    public static readonly List<string> Logins = [];

    public void Register(IContentRegistry content)
    {
        content.Npc(new ContentNpcSpec("Ticker#test", "prontera", 150, 150, 0, 111), async click =>
        {
            var api = content.Api;
            api.Dialog.Say(click.Context, TextBytes.From("tick"));
            await api.Dialog.Close(click.Context);
        });
        content.On<PlayerLogin>(e => { lock (Logins) Logins.Add(e.Name); });
        content.Every(TimeSpan.FromMilliseconds(10), () => { Interlocked.Increment(ref Ticks); return ValueTask.CompletedTask; });
    }
}

public sealed class SameNameModule : IContentModule
{
    public void Register(IContentRegistry content) =>
        content.Npc(new ContentNpcSpec("Display::Ticker#test", "prontera", 151, 150, 0, 111), _ => ValueTask.CompletedTask);
}

public sealed class BadPlacementModule : IContentModule
{
    public void Register(IContentRegistry content) =>
        content.Npc(new ContentNpcSpec("Nowhere#test", "no_such_map", 1, 1, 9, 111), _ => ValueTask.CompletedTask);
}

public sealed class ContentRuntimeTests : IDisposable
{
    private const int CharId = NpcTestApi.CharId;
    private readonly FakeDialog _dialog = new();
    private readonly FakeEvents _events = new();
    private readonly FakeGroup _inventory;
    private readonly Dictionary<string, long> _vars = [];
    private readonly IGameApi _api;
    private readonly FakeContentWorld _world;
    private readonly List<string> _log = [];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ro_content_" + Guid.NewGuid().ToString("N")[..8]);
    private int _itemCount;

    public ContentRuntimeTests()
    {
        var (game, gf) = FakeGroup.Create<IGameApi>();
        var (player, pf) = FakeGroup.Create<IPlayerApi>();
        var (inventory, inf) = FakeGroup.Create<IInventoryApi>();
        _inventory = inf;
        var (variables, vf) = FakeGroup.Create<IVariablesApi>(); // one character variable store
        gf.Handlers["get_Variables"] = _ => variables;
        vf.Handlers["Get"] = a => ApiResult<long>.Success(_vars.GetValueOrDefault(((string)a[1]!).ToLowerInvariant()));
        vf.Handlers["Set"] = a => { _vars[((string)a[1]!).ToLowerInvariant()] = (long)a[2]!; return ApiResult.Success; };
        gf.Handlers["get_Dialog"] = _ => _dialog;
        gf.Handlers["get_Events"] = _ => _events;
        gf.Handlers["get_Player"] = _ => player;
        gf.Handlers["get_Inventory"] = _ => inventory;
        pf.Handlers["Get"] = _ => ApiResult<PlayerInfo>.Success(new PlayerInfo(CharId, 2000001, "Tester", 0, 1, 1, 0, 0, 0, 40, 40, 11, 11,
            new MapPosition("prontera", 156, 191), new MapPosition("prontera", 156, 191), 0));
        inf.Handlers["Count"] = _ => ApiResult<int>.Success(_itemCount);
        inf.Handlers["Give"] = _ => { _itemCount++; return ApiResult.Success; };
        _api = game;
        _world = new FakeContentWorld(_dialog);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private ContentRuntime NewHost() => new(_api, _world, _log.Add) { DebounceMs = 100 };

    private static string BuiltContentDll => typeof(PronteraGreeter).Assembly.Location;

    private void CopyContent()
    {
        Directory.CreateDirectory(_dir);
        File.Copy(BuiltContentDll, Path.Combine(_dir, "RoServer.Content.dll"), overwrite: true);
    }

    private static async Task Until(Func<bool> condition, string what)
    {
        await TestWait.Until(condition, what: what);
    }

    [Fact]
    public void AnNpcTheWorldUnloadedIsNoLongerTheHosts()
    {
        // R6-7: a GM's /kick on a content NPC (ScriptUnits.UnloadNpc -> INpcScripts.Unloaded) forgets the id, so it is
        // no longer clicked or listed, and the next unload does not remove it again
        using var host = NewHost();
        host.LoadModules([typeof(TickingModule)], "test");
        var id = host.Npcs["Ticker#test"];
        host.Unloaded(id);
        Assert.False(host.Owns(id));
        Assert.False(host.Npcs.ContainsKey("Ticker#test"));
        Assert.False(host.Click(id, CharId));
        host.Unloaded(id); // twice: nothing
        host.Dispose();
        Assert.DoesNotContain(id, _world.Removed);
    }

    [Fact]
    public void ModulesDeclareNpcsThatClicksTalkTo()
    {
        using var host = NewHost();
        host.LoadModules([typeof(TickingModule)], "test");
        var id = host.Npcs["Ticker#test"];
        Assert.True(host.Owns(id));
        Assert.Equal(150, _world.Placed[id].X);

        Assert.True(host.Click(id, CharId));
        Assert.True(host.IsBusy(CharId));
        Assert.False(host.Click(id, CharId)); // one dialog per player (sd->npc_id)
        Assert.Equal(["open " + id, "mes tick", "close"], _dialog.Log);
        _dialog.Answer(ResultCode.Ok);   // the close button
        Assert.False(host.IsBusy(CharId));
        Assert.False(_dialog.Open);
    }

    [Fact]
    public async Task EventsAndTimersLiveAsLongAsTheContent()
    {
        var host = NewHost();
        host.LoadModules([typeof(TickingModule)], "test");
        _events.Publish(new PlayerLogin(CharId, 2000001, "Tester"));
        lock (TickingModule.Logins) Assert.Contains("Tester", TickingModule.Logins);
        await Until(() => Volatile.Read(ref TickingModule.Ticks) >= 2, "the timer ticks");

        host.Dispose();
        Assert.Empty(_events.Handlers);
        Assert.Empty(_world.Placed);
        var ticks = Volatile.Read(ref TickingModule.Ticks);
        await Task.Delay(100);
        Assert.True(Volatile.Read(ref TickingModule.Ticks) <= ticks + 1, "the timer stopped");
    }

    [Fact]
    public void ANameAnRathenaScriptDefinesIsRefused()
    {
        _world.Legacy["ContentGreeter#prt"] = "npc/re/cities/prontera.txt:42";
        using var host = NewHost();
        var ex = Assert.Throws<ContentLoadException>(() => host.Load([typeof(PronteraGreeter).Assembly], "RoServer.Content"));
        var error = Assert.Single(ex.Errors);
        Assert.Contains("'ContentGreeter#prt'", error);
        Assert.Contains("npc/re/cities/prontera.txt:42", error);
        Assert.Contains(typeof(PronteraGreeter).FullName!, error);
        Assert.Empty(_world.Placed); // nothing placed when the check fails
    }

    [Fact]
    public void DuplicateNamesAndBadPlacementsAreRefusedTogether()
    {
        using var host = NewHost();
        var ex = Assert.Throws<ContentLoadException>(() => host.LoadModules([typeof(TickingModule), typeof(SameNameModule), typeof(BadPlacementModule)], "test"));
        Assert.Contains(ex.Errors, e => e.Contains("'Ticker#test' is also defined by", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("unknown map 'no_such_map'", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("Dir must be 0..7", StringComparison.Ordinal));
        Assert.Empty(_world.Placed);
    }

    [Fact]
    public void NamesSplitLikeNpcParsename()
    {
        Assert.Equal(("迎賓員", "ContentGreeter#prt"), ContentRuntime.ParseName("迎賓員::ContentGreeter#prt"));
        Assert.Equal(("Guide#ct1", "Guide#ct1"), ContentRuntime.ParseName("Guide#ct1"));
    }

    [Fact]
    public async Task HotReloadClosesDialogsReplacesNpcsAndUnloadsTheOldContent()
    {
        CopyContent();
        var host = NewHost();
        var reloads = new List<IReadOnlyList<string>?>();
        host.Reloaded += e => { lock (reloads) reloads.Add(e); };
        host.LoadFolder(_dir);
        host.Watch();
        var first = host.Npcs["ContentGreeter#prt"];

        // a player stands in the greeter's dialog, waiting for "next"
        Assert.True(host.Click(first, CharId));
        Assert.Equal("next", _dialog.Waiting);

        // the build writes a new DLL: the dialog is closed, the NPC placed again, the old context unloaded
        File.WriteAllBytes(Path.Combine(_dir, "RoServer.Content.dll"), File.ReadAllBytes(BuiltContentDll));
        await Until(() => { lock (reloads) return reloads.Count >= 1; }, "the watcher reloads");
        lock (reloads) Assert.Null(reloads[0]);
        Assert.Equal([(CharId, first)], _world.Closed);
        Assert.Contains("cancelled", _dialog.Log);
        Assert.False(host.IsBusy(CharId));
        Assert.Contains(first, _world.Removed);
        var second = host.Npcs["ContentGreeter#prt"];
        Assert.NotEqual(first, second);
        Assert.False(host.Owns(first));
        Assert.Equal(2, host.Loads);
        Assert.True(Unloaded(host), "the old AssemblyLoadContext is collected");

        // the new content talks: the whole greeter dialog, the gift given once
        await TalkToGreeter(host, second);
        Assert.Equal(1, _itemCount);

        // invalid content (not an assembly) is refused and the running content stays
        File.WriteAllText(Path.Combine(_dir, "Broken.dll"), "not a dll");
        IReadOnlyList<string>? refused = null;
        await TestWait.Until(() => { lock (reloads) return (refused = reloads.Skip(1).FirstOrDefault(r => r is not null)) is not null; });
        Assert.NotNull(refused);
        Assert.Equal(second, host.Npcs["ContentGreeter#prt"]);
        Assert.True(host.Owns(second));

        // removing the content removes its NPC
        File.Delete(Path.Combine(_dir, "Broken.dll"));
        File.Delete(Path.Combine(_dir, "RoServer.Content.dll"));
        await Until(() => host.Npcs.Count == 0, "the NPC goes with its DLL");
        Assert.Contains(second, _world.Removed);
        host.Dispose();
    }

    private async Task TalkToGreeter(ContentRuntime host, int npcId)
    {
        _dialog.Log.Clear();
        Assert.True(host.Click(npcId, CharId));
        Assert.Equal("next", _dialog.Waiting);
        _dialog.Answer(ResultCode.Ok);
        Assert.Equal("menu", _dialog.Waiting);
        _dialog.Answer(ApiResult<int>.Success(1)); // 收下見面禮
        Assert.Equal("close", _dialog.Waiting);
        _dialog.Answer(ResultCode.Ok);
        await Until(() => !host.IsBusy(CharId), "the dialog ends");
        Assert.Contains(_inventory.Calls, c => c.Method == "Give" && ((ItemAmount)c.Args[1]!).ItemId == PronteraGreeter.GiftItem);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Unloaded(ContentRuntime host)
    {
        for (var i = 0; i < 20 && host.LastUnloaded?.IsAlive == true; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return host.LastUnloaded is { IsAlive: false };
    }
}
