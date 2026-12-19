// Wave 0 P0-10 (918-code-review-and-refactor-plan.md §2): the content host's click / reload race, waiting for the old
// timers when the content switches, and the rollback when new content fails to start.
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Scripting.Tests;

/// <summary>Two NPCs; the second one's placement can be made to fail (FakeContentWorld.FailPlace).</summary>
public sealed class TwoNpcModule : IContentModule
{
    public void Register(IContentRegistry content)
    {
        content.Npc(new ContentNpcSpec("First#w0", "prontera", 140, 140, 0, 111), _ => ValueTask.CompletedTask);
        content.Npc(new ContentNpcSpec("Second#w0", "prontera", 141, 140, 0, 111), _ => ValueTask.CompletedTask);
        content.On<PlayerLogin>(_ => { });
    }
}

/// <summary>A timer whose tick blocks until the test lets it go.</summary>
public sealed class BlockingTimerModule : IContentModule
{
    public static readonly ManualResetEventSlim Entered = new(), Release = new();
    public static int Running;

    public void Register(IContentRegistry content) =>
        content.Every(TimeSpan.FromMilliseconds(5), () =>
        {
            Interlocked.Increment(ref Running);
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(30));
            Interlocked.Decrement(ref Running);
            return ValueTask.CompletedTask;
        });
}

public sealed class ContentRuntimeWave0Tests
{
    private readonly FakeDialog _dialog = new();
    private readonly FakeEvents _events = new();
    private readonly FakeContentWorld _world;
    private readonly IGameApi _api;

    public ContentRuntimeWave0Tests()
    {
        var (game, gf) = FakeGroup.Create<IGameApi>();
        gf.Handlers["get_Dialog"] = _ => _dialog;
        gf.Handlers["get_Events"] = _ => _events;
        _api = game;
        _world = new FakeContentWorld(_dialog);
    }

    [Fact]
    public void AClickWhoseNpcWentAwayWhileItsSessionOpenedDoesNotRun()
    {
        using var host = new ContentRuntime(_api, _world);
        host.LoadModules([typeof(TickingModule)], "first");
        var id = host.Npcs["Ticker#test"];
        // the reload runs while Dialog.Open is in progress (before Wave 0 the click went on with a removed NPC)
        _dialog.OnOpen = () => { _dialog.OnOpen = null; host.LoadModules([typeof(TwoNpcModule)], "second"); };
        Assert.False(host.Click(id, NpcTestApi.CharId));
        Assert.False(host.IsBusy(NpcTestApi.CharId));
        Assert.DoesNotContain("mes tick", _dialog.Log);
        Assert.Contains("release", _dialog.Log);
        Assert.False(_dialog.Open);
        Assert.False(host.Owns(id));
    }

    [Fact]
    public void ContentThatFailsToStartIsTakenAwayAndTheOldContentRunsAgain()
    {
        using var host = new ContentRuntime(_api, _world);
        host.LoadModules([typeof(TickingModule)], "first");
        _world.FailPlace.Add("Second#w0");
        var ex = Assert.Throws<ContentLoadException>(() => host.LoadModules([typeof(TwoNpcModule)], "second"));
        Assert.Contains("cannot place Second#w0", Assert.Single(ex.Errors));
        // First#w0 was placed and taken away again; the old content is back with its NPC and its event handler
        Assert.Equal(["Ticker#test"], host.Npcs.Keys);
        lock (_world.Placed) Assert.Equal(["Ticker#test"], _world.Placed.Values.Select(n => n.Name));
        lock (_events.Handlers) Assert.Single(_events.Handlers);
        Assert.Equal(1, host.Loads);
        Assert.True(host.Click(host.Npcs["Ticker#test"], NpcTestApi.CharId));
    }

    [Fact]
    public async Task SwitchingContentWaitsForATimerTickThatIsRunning()
    {
        using var host = new ContentRuntime(_api, _world);
        BlockingTimerModule.Release.Reset();
        BlockingTimerModule.Entered.Reset();
        host.LoadModules([typeof(BlockingTimerModule)], "first");
        Assert.True(BlockingTimerModule.Entered.Wait(TimeSpan.FromSeconds(30)));
        var swap = Task.Run(() => host.LoadModules([typeof(TwoNpcModule)], "second"));
        // a fixed host cannot finish the switch while the old tick runs, however long this waits
        Assert.NotSame(swap, await Task.WhenAny(swap, Task.Delay(300)));
        BlockingTimerModule.Release.Set();
        Assert.Same(swap, await Task.WhenAny(swap, Task.Delay(TimeSpan.FromSeconds(30))));
        await swap;
        Assert.Equal(0, Volatile.Read(ref BlockingTimerModule.Running)); // the old timer is done once the switch returns
    }
}
