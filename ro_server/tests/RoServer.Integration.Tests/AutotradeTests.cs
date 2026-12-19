// @autotrade on the real server: the shop stays when the connection closes and its rows are written with autotrade = 1
// (table vendings, db/migrations/0014), the stored shop comes back as at server start (do_init_vending_autotrade ->
// vending_reopen), and a buyer who empties the offline shop makes the vendor leave. rathena commit 1c33058.
using System.Text;
using Dapper;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class AutotradeTests(ServerFixture f)
{
    private const int RedPotion = 501;

    private static async Task<bool> Until(Func<bool> done)
    {
        await TestWait.Until(done);
        return done();
    }

    private async Task<Player> OnMapAsync(int cid)
    {
        Player? p = null;
        Assert.True(await Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true }));
        return p!;
    }

    [Fact]
    public async Task AnOfflineShopStaysComesBackAndClosesWhenSoldOut()
    {
        var sellerUser = await f.NewAccountWithCharAsync(group: 1); // groups.yml: Super Player has @autotrade, Player (0) has not
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(sellerUser);
            cid = (int)c.CharList!.Characters[0].Gid;
            var p = await OnMapAsync(cid);
            var map = p.Map!;
            var opened = await map.Actor.Ask(() =>
            {
                p.Skills[Vending.SkillVending] = 10;
                Cart.Set(f.Server.World, p, 1, requireSkill: false);
                InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = RedPotion, Identify = true }, 3);
                Cart.Put(f.Server.World, p, p.Inventory.First(i => i.NameId == RedPotion).Index, 3);
                return Vending.OpenShop(f.Server.World, p, Encoding.Latin1.GetBytes("Offline"), [(2, 3, 7)], requirePrevend: false);
            });
            Assert.Equal(0, opened);
            await c.SayAsync("@autotrade"); // a Super Player command (groups.yml group 1)
            Assert.Equal(15, ScNotifyBan.Decode(await c.Map!.ExpectAsync(ScNotifyBan.PacketId)).ErrorCode); // clif_authfail_fd(fd, 15)
        }
        // the closed connection is handled on the server's side (MapServer.KeepAutotrader puts a client that sends nowhere)
        Assert.True(await Until(() => f.Server.World.OnlineByChar(cid)?.Client.GetType().Name == "AutotradeClient"));
        var vendor = f.Server.World.OnlineByChar(cid);
        Assert.NotNull(vendor); // the character stays
        Assert.True(Vending.IsOpen(vendor));

        // the save of the closing connection wrote the shop with autotrade = 1
        await using (var check = await new Db(f.Config.Database).OpenAsync())
            Assert.True(await Until(() => check.ExecuteScalar<int>("SELECT COUNT(*) FROM vendings WHERE char_id = @cid AND autotrade = 1", new { cid }) == 1));
        var shops = await AutotradeStore.TakeAllAsync(new Db(f.Config.Database), load: true);
        var shop = shops.Single(s => s.CharId == cid);
        Assert.Equal(("Offline", 1), (Encoding.Latin1.GetString(shop.Title), shop.Autotrade));
        Assert.Equal(3, Assert.Single(shop.Items).Amount);

        // as after a restart: the character is gone, then the stored shop is loaded again
        Assert.True(f.Server.Api.Admin.Kick(new CallContext(Caller.System), cid).Ok);
        Assert.True(await Until(() => f.Server.World.OnlineByChar(cid) is null));
        await using (var db0 = await new Db(f.Config.Database).OpenAsync())
            await db0.ExecuteAsync("UPDATE \"char\" SET last_login = NULL WHERE char_id = @cid", new { cid });
        Assert.Equal(1, await f.Server.Map.RestoreAutotradersAsync([shop], f.Server.Accounts));
        vendor = await OnMapAsync(cid);
        // the autotrader's auth request marks it online and writes last_login (char_mapif.cpp:1033-1048, char.cpp:121-124)
        await using (var db1 = await new Db(f.Config.Database).OpenAsync())
            Assert.NotNull(await db1.ExecuteScalarAsync<DateTime?>("SELECT last_login FROM \"char\" WHERE char_id = @cid", new { cid }));
        Assert.True(await Until(() => Vending.IsOpen(vendor)), "feature.autotrade_open_delay passed"); // pc_autotrade_timer
        Assert.True(Autotrade.IsOn(vendor));
        Assert.Equal(3, VendingState.Of(vendor).Entries.Single().Amount);

        // a buyer empties the shop: it closes and the vendor leaves (vending_purchasereq)
        var buyerUser = await f.NewAccountWithCharAsync();
        await using var b = new TestClient(f);
        await b.EnterMapAsync(buyerUser);
        var buyer = await OnMapAsync((int)b.CharList!.Characters[0].Gid);
        Assert.Same(buyer.Map, vendor.Map);
        var vmap = vendor.Map!;
        var before = await vmap.Actor.Ask(() => buyer.Inventory.Where(i => i.NameId == RedPotion).Sum(i => i.Amount));
        var result = await vmap.Actor.Ask(() =>
        {
            buyer.Character.Zeny = 1000;
            return Vending.Purchase(f.Server.World, vmap, buyer, vendor.Id, VendingState.Of(vendor).VenderId, [(3, 2)]);
        });
        Assert.Equal(VendResult.Success, result);
        Assert.Equal(before + 3, buyer.Inventory.Where(i => i.NameId == RedPotion).Sum(i => i.Amount));
        Assert.True(await Until(() => f.Server.World.OnlineByChar(cid) is null));
        await using var db = await new Db(f.Config.Database).OpenAsync();
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM vendings WHERE char_id = @cid", new { cid }));
        Assert.InRange(await db.ExecuteScalarAsync<int>("SELECT zeny FROM \"char\" WHERE char_id = @cid", new { cid }), 21, int.MaxValue); // 3 x 7 saved at map_quit
    }

    private const int Jellopy = 909;

    [Fact]
    public async Task AnOfflineBuyingStoreIsStoredAndComesBack()
    {
        var user = await f.NewAccountWithCharAsync(group: 1); // Super Player: @autotrade
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var p = await OnMapAsync(cid);
            var opened = await p.Map!.Actor.Ask(() =>
            {
                p.Character.Zeny = 1000;
                InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = Jellopy, Identify = true }, 1); // at least one must be owned
                return BuyingStore.Create(f.Server.World, p, 500, true, Encoding.Latin1.GetBytes("Buying"), [(Jellopy, 3, 10)], requireSetup: false);
            });
            Assert.Equal(0, opened);
            await c.SayAsync("@autotrade");
            Assert.Equal(15, ScNotifyBan.Decode(await c.Map!.ExpectAsync(ScNotifyBan.PacketId)).ErrorCode);
        }
        // the save of the closing connection wrote the store with autotrade = 1 (buyingstore_create)
        await using (var check = await new Db(f.Config.Database).OpenAsync())
            Assert.True(await Until(() => check.ExecuteScalar<int>("SELECT COUNT(*) FROM buyingstores WHERE char_id = @cid AND autotrade = 1 AND \"limit\" = 500", new { cid }) == 1));
        var stores = await AutotradeStore.TakeAllBuyingStoresAsync(new Db(f.Config.Database), load: true);
        var store = stores.Single(s => s.CharId == cid);
        Assert.Equal(("Buying", 500), (Encoding.Latin1.GetString(store.Title), store.Limit));
        Assert.Equal(new AutotradeBuyingItem(0, Jellopy, 3, 10), Assert.Single(store.Items));

        // as after a restart: do_init_buyingstore_autotrade -> buyingstore_reopen
        Assert.True(f.Server.Api.Admin.Kick(new CallContext(Caller.System), cid).Ok);
        Assert.True(await Until(() => f.Server.World.OnlineByChar(cid) is null));
        Assert.Equal(1, await f.Server.Map.RestoreBuyingAutotradersAsync([store], f.Server.Accounts));
        var buyer = await OnMapAsync(cid);
        Assert.True(await Until(() => BuyingStoreState.Of(buyer).Open), "feature.autotrade_open_delay passed");
        Assert.True(Autotrade.IsOn(buyer));
        Assert.Equal(500, BuyingStoreState.Of(buyer).ZenyLimit);
        // the immediate save wrote the rows again
        await using (var check = await new Db(f.Config.Database).OpenAsync())
            Assert.True(await Until(() => check.ExecuteScalar<int>("SELECT COUNT(*) FROM buyingstore_items i JOIN buyingstores b ON b.id = i.buyingstore_id WHERE b.char_id = @cid", new { cid }) == 1));
        Assert.True(f.Server.Api.Admin.Kick(new CallContext(Caller.System), cid).Ok);
        Assert.True(await Until(() => f.Server.World.OnlineByChar(cid) is null));
    }
}
