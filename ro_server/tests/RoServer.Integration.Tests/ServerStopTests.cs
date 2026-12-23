// Code review R7-3: a stop closes the connections and waits for their handlers (LeaveAsync, the logout saves) before the
// final save, so what a player did while the server stopped is saved and nobody acts after it. Code review R8-2: the stop
// also waits for the queued shop stock, party and friend writes.
using RoServer.Core.Economy;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

/// <summary>A server of its own that a test stops (ServerFixture's server is shared by a collection).</summary>
public sealed class StoppableServerFixture : ServerFixture
{
    public CancellationTokenSource Stop { get; private set; } = null!;
    public Task Run { get; private set; } = null!;

    protected override async Task<Started> StartServerAsync()
    {
        var started = await StartAsync();
        (Stop, Run) = (started.Stop, started.Run);
        return started;
    }
}

/// <summary>A store whose first write takes 2 s, longer than the rest of a stop; Writes counts the finished ones.</summary>
public class SlowStore : System.Reflection.DispatchProxy
{
    private object _real = null!;
    private int _calls, _writes;
    public int Writes => Volatile.Read(ref _writes);

    public static T Of<T>(T real, out SlowStore slow) where T : class
    {
        var proxy = Create<T, SlowStore>();
        slow = (SlowStore)(object)proxy;
        slow._real = real;
        return proxy;
    }

    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) =>
        method!.ReturnType == typeof(Task) ? WriteAsync(method, args) : method.Invoke(_real, args); // Task<T>: a read

    private async Task WriteAsync(System.Reflection.MethodInfo method, object?[]? args)
    {
        if (Interlocked.Increment(ref _calls) == 1) await Task.Delay(TimeSpan.FromSeconds(2));
        await (Task)method.Invoke(_real, args)!;
        Interlocked.Increment(ref _writes);
    }
}

public sealed class ServerStopTests(StoppableServerFixture f) : IClassFixture<StoppableServerFixture>
{
    [Fact]
    public async Task AStopClosesTheConnectionsAndSavesWhatTheyDidLast()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 180);
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        RoServer.Core.Units.Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });

        // R8-2: stock and party writes still queued when the stop comes
        var w = f.Server.World;
        w.MarketShops = SlowStore.Of(w.MarketShops!, out var market);
        w.BarterShops = SlowStore.Of(w.BarterShops!, out var barter);
        w.Social.Store = SlowStore.Of(w.Social.Store, out var social);
        NpcMarket.DelFromSql(w, "stop_test", 501);
        NpcMarket.DelFromSql(w, "stop_test", 502);
        var barterItems = w.Npcs.All.Where(n => n.Spawn.Barter is not null).Sum(n => n.Spawn.Barter!.Items.Count);
        var refresh = NpcBarter.StartAsync(w); // one write for each barter item
        await p!.Map!.Actor.Ask(() => { w.Social.Parties.SetRefuseInvites(p, true); return 0; });

        // a walk the server accepts while it stops
        await c.Map!.SendAsync(new CzRequestMove2 { Dest = new Pos(156, 180, 0) });
        await TestWait.Until(() => p!.X != 150, what: "the walk started");
        await f.Stop.CancelAsync();
        await f.Run.WaitAsync(TimeSpan.FromSeconds(60));

        // the connection was closed and its handler ran (LeaveAsync): the player is out before the final save
        await Assert.ThrowsAsync<EndOfStreamException>(async () => { while (true) await c.Map.ExpectAsync(0xffff, 5); });
        Assert.Null(f.Server.World.OnlineByChar(cid));
        var row = await f.Server.Chars.GetAsync(cid);
        Assert.Equal(("prontera", p!.X, p.Y), (row!.LastMap, (int)row.LastX, (int)row.LastY));
        Assert.True(refresh.IsCompletedSuccessfully);
        Assert.Equal(2, market.Writes);
        Assert.Equal(barterItems, barter.Writes);
        Assert.Equal(1, social.Writes);
        Assert.True(await new RoServer.Modules.Persistence.SocialStore(f.Db).GetDisablePartyInviteAsync(cid));
    }
}
