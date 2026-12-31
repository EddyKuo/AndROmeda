// Code review R7-3: a stop closes the connections and waits for their handlers (LeaveAsync, the logout saves) before the
// final save, so what a player did while the server stopped is saved and nobody acts after it. Code review R8-2: the stop
// also waits for the queued shop stock, party and friend writes. R9-3: it waits for a character that is leaving without a
// connection (an offline vendor) too, and stops the plugins before it empties those queues.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

/// <summary>A server of its own that a test stops (ServerFixture's server is shared by a collection).</summary>
public class StoppableServerFixture : ServerFixture
{
    public CancellationTokenSource Stop { get; private set; } = null!;
    public Task Run { get; private set; } = null!;

    protected override async Task<Started> StartServerAsync()
    {
        var started = await StartStoppableAsync();
        (Stop, Run) = (started.Stop, started.Run);
        return started;
    }

    protected virtual Task<Started> StartStoppableAsync() => StartAsync();
}

/// <summary>The same without NPCs, and with ports that tell when the stop waits for the characters that are leaving.</summary>
public sealed class WatchedStopFixture : StoppableServerFixture
{
    public WatchedNetwork Network { get; private set; } = null!;

    protected override Task<Started> StartStoppableAsync() =>
        StartAsync(c => c.LoadNpcs = false, server => Network = new WatchedNetwork(ServerNetwork.Create(server)));
}

public sealed class WatchedNetwork(IServerNetwork ports) : IServerNetwork
{
    private readonly TaskCompletionSource _flushing = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Done once the stop waits for those leaving.</summary>
    public Task Flushing => _flushing.Task;

    public Task RestoreAutotradersAsync() => ports.RestoreAutotradersAsync();
    public Task RunAsync(CancellationToken stop) => ports.RunAsync(stop);
    public Task<int> SaveAllAsync(bool waitForTrades = false) => ports.SaveAllAsync(waitForTrades);
    public IPacketInjector Injector => ports.Injector;

    public Task<long> FlushAsync()
    {
        var flush = ports.FlushAsync();
        _flushing.TrySetResult();
        return flush;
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

/// <summary>Writes to the GM command log when it is told to stop, as a plugin that closes its books would.</summary>
public sealed class LastWordPlugin : IRoPlugin
{
    public static Action LastWord { get; set; } = static () => { };

    public PluginMetadata Meta { get; } = new("lastword", new Version(1, 0));

    public void Load(IPluginContext plugin) => plugin.Background(async stop =>
    {
        try { await Task.Delay(Timeout.Infinite, stop); }
        catch (OperationCanceledException) { LastWord(); }
    });

    public void Unload() { }
}

[Collection("server stop")] // one after the other: each has a server of its own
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

        // R9-3: a plugin still queues a write while it stops
        w.AtCommandLogStore = SlowStore.Of(w.AtCommandLogStore!, out var log);
        LastWordPlugin.LastWord = () => AtCommandLog.Write(w, 99, 0, 0, "lastword", "", "@lastword");
        f.Server.Content!.Runtime.LoadPluginTypes("lastword", [typeof(LastWordPlugin)]);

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
        Assert.Equal(1, log.Writes);
        Assert.True(await new RoServer.Modules.Persistence.SocialStore(f.Db).GetDisablePartyInviteAsync(cid));
    }
}

[Collection("server stop")]
public sealed class ServerStopLeavingTests(WatchedStopFixture f) : IClassFixture<WatchedStopFixture>
{
    private const int RedPotion = 501;

    /// <summary>A character with an open shop and no connection (@autotrade), its shop stored.</summary>
    private async Task<Player> OfflineVendorAsync()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        var w = f.Server.World;
        Assert.Equal((0, 0), await p!.Map!.Actor.Ask(() =>
        {
            p.Skills[Vending.SkillVending] = 10;
            Cart.Set(w, p, 1, requireSkill: false);
            InventoryOps.Add(p, w.Data, new InventoryItem { NameId = RedPotion, Identify = true }, 3);
            Cart.Put(w, p, p.Inventory.First(i => i.NameId == RedPotion).Index, 3);
            return (Vending.OpenShop(w, p, Encoding.Latin1.GetBytes("Offline"), [(2, 3, 7)], requirePrevend: false), Autotrade.Start(p.Map!, p, 0));
        }));
        await TestWait.Until(async () => await StoredShopsAsync(cid) == 1);
        return p;
    }

    /// <summary>The shops of the character that the next start opens again (AutotradeStore.LoadShopsAsync).</summary>
    private async Task<int> StoredShopsAsync(int cid)
    {
        await using var c = await f.Db.OpenAsync();
        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(c,
            "SELECT COUNT(DISTINCT v.id) FROM vendings v JOIN vending_items i ON i.vending_id = v.id WHERE v.char_id = @cid AND v.autotrade = 1", new { cid });
    }

    [Fact]
    public async Task AStopWaitsForAnOfflineVendorThatIsLeaving()
    {
        var vendor = await OfflineVendorAsync();
        await vendor.Map!.Actor.Ask(() => vendor.Character.Zeny = 4321); // only its last save has this

        // kicked: it is off its map and its last save waits, when the stop comes
        using (var hold = await f.Store.Players.HoldSavesAsync())
        {
            Assert.True(f.Server.Api.Admin.Kick(new CallContext(Caller.System), vendor.CharId).Ok);
            await TestWait.Until(() => vendor.Map is null && vendor.PendingMap is null);
            await f.Stop.CancelAsync();
            // the save goes on once the stop waits for it; a stop that does not wait ends here
            if (await Task.WhenAny(f.Run, f.Network.Flushing) != f.Run)
            {
                Assert.NotNull(f.Server.World.OnlineByChar(vendor.CharId));
                hold.Dispose();
            }
            await f.Run.WaitAsync(TimeSpan.FromSeconds(60));

            // the process ends now: this is what the next start finds
            var zeny = (await f.Server.Chars.GetAsync(vendor.CharId))!.Zeny;
            Assert.Equal((4321, 0), (zeny, await StoredShopsAsync(vendor.CharId)));
            Assert.Null(f.Server.World.OnlineByChar(vendor.CharId));
        }
    }
}
