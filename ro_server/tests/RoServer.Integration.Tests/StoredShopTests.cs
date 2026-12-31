// The stored @autotrade shops between the start of the server and feature.autotrade_open_delay (code review R9-3): they
// are not open yet, and a stop or a crash at that moment must not lose them. The server here starts on a database that
// has some, as after a restart; the delay is so long that they never open during the test.
using System.Text;
using Dapper;
using RoServer.Core.Items;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

public sealed class StoredShopsFixture : StoppableServerFixture
{
    public int Vendor { get; private set; }
    public int Buyer { get; private set; }
    /// <summary>Has a stored shop, but stands on a map that does not exist: its shop cannot open.</summary>
    public int Lost { get; private set; }

    protected override Task<Started> StartStoppableAsync() => StartAsync(c => c.LoadNpcs = false, server =>
    {
        Assert.True(server.World.Data.Battle.Set("feature.autotrade_open_delay", "3600000"));
        return ServerNetwork.Create(server);
    }, async store =>
    {
        (Vendor, Buyer, Lost) = (await StoreAsync(store, 11), await StoreAsync(store, 12, buying: true), await StoreAsync(store, 13, "no_such_map"));
    });

    private static async Task<int> StoreAsync(PostgresPersistence store, int id, string map = "prontera", bool buying = false)
    {
        var (aid, cid) = await NewCharAsync(store.Accounts, store.Chars, $"stored{id}", map);
        await using var c = await store.Db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var title = Encoding.Latin1.GetBytes("Stored");
        if (buying)
            await AutotradeStore.WriteBuyingStoreAsync(c, tx, cid, new(id, aid, cid, "M", map, 156, 191, title, 500, 4, 0, 1, 1, [new(0, 909, 3, 10)]));
        else
            await AutotradeStore.WriteAsync(c, tx, cid, new(id, aid, cid, "M", map, 156, 191, title, 4, 0, 1, 1, [new(0, 1, 3, 7)]));
        await tx.CommitAsync();
        return cid;
    }
}

[Collection("server stop")]
public sealed class StoredShopTests(StoredShopsFixture f) : IClassFixture<StoredShopsFixture>
{
    /// <summary>The shops and buying stores of the vendor, the buyer and the lost one that the next start opens.</summary>
    private async Task<(int Vendor, int Buyer, int Lost)> StoredAsync()
    {
        await using var c = await f.Db.OpenAsync();
        return await c.QuerySingleAsync<(int, int, int)>(
            """
            SELECT (SELECT COUNT(*) FROM vendings JOIN vending_items ON vending_id = id WHERE char_id = @Vendor AND autotrade = 1)::int,
                   (SELECT COUNT(*) FROM buyingstores JOIN buyingstore_items ON buyingstore_id = id WHERE char_id = @Buyer AND autotrade = 1)::int,
                   (SELECT COUNT(*) FROM vendings WHERE char_id = @Lost)::int
            """, new { f.Vendor, f.Buyer, f.Lost });
    }

    [Fact]
    public async Task ACrashOrAStopBeforeTheStoredShopsAreOpenKeepsThem()
    {
        var w = f.Server.World;
        Assert.True(Autotrade.IsOn(w.OnlineByChar(f.Vendor)!));
        Assert.True(Autotrade.IsOn(w.OnlineByChar(f.Buyer)!));
        Assert.Null(w.OnlineByChar(f.Lost)); // it can never open: its rows go, as in rathena
        var crash = await StoredAsync();
        await f.Stop.CancelAsync();
        await f.Run.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(((1, 1, 0), (1, 1, 0)), (crash, await StoredAsync()));
    }
}
