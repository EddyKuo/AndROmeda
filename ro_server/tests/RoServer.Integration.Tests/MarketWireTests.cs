// M4 economy over real sockets and the test database: two clients vend and buy, a buying store buys from a
// seller, a RODEX mail carries an attachment and zeny to the receiver, and a database failure injected with
// MCP fault_inject before COMMIT leaves the database as it was (db_diff empty) and the players as they were
// (M4-2 chaos: no duplicated and no lost items).
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Dapper;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Mcp;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class MarketWireTests(ServerFixture f)
{
    private const int RedPotion = 501;

    private McpTools Tools(out McpEventLog log)
    {
        log = new McpEventLog(f.Server.Api.Events);
        return new McpTools(f.Server.Api, f.Server.Gm, log, new DbSnapshots(f.Db), faults: f.Store.Players.Faults);
    }

    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync(int x, int y)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        return (c, cid, f.Server.World.OnlineByChar(cid)!);
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private async Task<long> CountAsync(string sql, object args)
    {
        await using var c = await f.Db.OpenAsync();
        return await c.ExecuteScalarAsync<long>(sql, args);
    }

    private Task<long> PotionsAsync(int cid, int container) => CountAsync(
        "SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @cid AND container = @container AND nameid = 501", new { cid, container });

    private Task<long> ZenyAsync(int cid) => CountAsync("SELECT zeny FROM \"char\" WHERE char_id = @cid", new { cid });

    private int PotionIndex(int cid) =>
        f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!.Items.First(i => i.ItemId == RedPotion).Index;

    /// <summary>A merchant with a cart holding 5 potions and an open shop selling 4 of them at 100 each.</summary>
    private async Task<(TestClient Client, int CharId, Player Live, int VenderId)> VendorAsync(int x, int y)
    {
        var (c, cid, live) = await EnterAsync(x, y);
        var ctx = new CallContext(Caller.System, cid);
        Assert.True(f.Server.Api.Market.SetCart(ctx, 1, requireSkill: false).Ok);
        Assert.Equal((byte)1, ZcInventoryStart.Decode(await c.Map!.ExpectAsync(ZcInventoryStart.PacketId)).InvType); // the cart list
        await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 5 });
        var added = ZcAddItemToCart.Decode(await c.Map.ExpectAsync(ZcAddItemToCart.PacketId));
        Assert.Equal((2, 5), ((int)added.Index, added.Amount));
        Assert.Equal(5, await PotionsAsync(cid, MarketStore.CartContainer)); // written before the client heard of it
        Assert.Equal(0, await PotionsAsync(cid, 0));
        Assert.True(f.Server.Api.Market.OpenVending(ctx, "Potions", [new VendSlot(0, 4, 100)]).Ok);
        Assert.Equal(0, ZcAckOpenstore2.Decode(await c.Map.ExpectAsync(ZcAckOpenstore2.PacketId)).Result);
        var shop = f.Server.Api.Market.GetVending(new CallContext(Caller.System), cid).Value!;
        return (c, cid, live, shop.VenderId);
    }

    [Fact]
    public async Task DbKillFiresAtTheChosenWriteBeforeCommit()
    {
        // MCP fault_inject db_kill (PRD §10 layer 7, tools/gate/crash_test.py): the count-th economy write from now ends
        // the process after its rows are written and before COMMIT. Here the kill hook throws instead, so the write rolls
        // back the way PostgreSQL rolls back the open transaction of a dead process.
        var (c, cid, _) = await EnterAsync(150, 180);
        await using var _c = c;
        var tools = Tools(out _);
        Assert.True(f.Server.Api.Market.SetCart(new CallContext(Caller.System, cid), 1, requireSkill: false).Ok);
        await c.Map!.ExpectAsync(ZcInventoryStart.PacketId);
        var faults = f.Store.Players.Faults;
        var kill = faults.Kill;
        var killed = 0;
        faults.Kill = () => { killed++; throw new InvalidOperationException("db_kill (test hook)"); };
        try
        {
            Assert.Equal(ResultCode.InvalidArgument, tools.FaultInject(McpLevel.Admin, "db_kill", 0).Code);
            Assert.Equal(ResultCode.NotPermitted, tools.FaultInject(McpLevel.Control, "db_kill", 1).Code);
            Assert.Equal(ResultCode.Ok, tools.FaultInject(McpLevel.Admin, "db_kill", 2).Code);
            // the first write commits
            await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 1 });
            await c.Map.ExpectAsync(ZcAddItemToCart.PacketId);
            Assert.Equal(1, await PotionsAsync(cid, MarketStore.CartContainer));
            Assert.Equal(0, killed);
            // the second reaches the kill before COMMIT: nothing of it stays
            await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 1 });
            await TestWait.Until(() => killed != 0);
            await c.Map.DrainAsync(0.3);
            Assert.Equal(1, killed);
            Assert.Equal(1, await PotionsAsync(cid, MarketStore.CartContainer));
            Assert.Equal(4, await PotionsAsync(cid, 0));
            Assert.False(faults.Armed);
        }
        finally
        {
            faults.Kill = kill;
            faults.Clear();
        }
    }

    [Fact]
    public async Task TwoClientsVendAndBuyAndAFailedWriteChangesNothing()
    {
        var tools = Tools(out var log);
        using var __ = log;
        var (s, sCid, sLive, venderId) = await VendorAsync(150, 180);
        var (b, bCid, _) = await EnterAsync(151, 180);
        await using var _s = s;
        await using var _b = b;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, bCid), 1000).Ok);
        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        var sZeny = await ZenyAsync(sCid);

        await b.Map!.SendAsync(new CzReqBuyFrommc { Aid = (uint)sLive.AccountId });
        var list = ZcPcPurchaseItemlistFrommc.Decode(await b.Map.ExpectAsync(ZcPcPurchaseItemlistFrommc.PacketId));
        Assert.Equal(((uint)venderId, 4, 100u), (list.VenderId, (int)list.Items[0].Amount, list.Items[0].Price));
        await b.Map.SendAsync(new CzPcPurchaseItemlistFrommc2
        {
            Aid = (uint)sLive.AccountId, UniqueId = (uint)venderId, Items = [new CzPurchaseItemFrommc { Count = 2, Index = 2 }],
        });
        var sold = ZcDeleteitemFromMcstore2.Decode(await s.Map!.ExpectAsync(ZcDeleteitemFromMcstore2.PacketId));
        Assert.Equal((2, (uint)bCid, 200), ((int)sold.Amount, sold.BuyerCid, sold.Zeny));
        Assert.Equal(7, await PotionsAsync(bCid, 0));
        Assert.Equal(3, await PotionsAsync(sCid, MarketStore.CartContainer));
        Assert.Equal(800, await ZenyAsync(bCid));
        Assert.Equal(sZeny + 200, await ZenyAsync(sCid));

        // the same purchase with the database failing: nothing changes, the buyer is told it failed
        var held = await f.QuietDbAsync(sCid, bCid);
        Assert.Equal(ResultCode.Ok, (await tools.DbSnapshotAsync(McpLevel.Admin, "m4_vend")).Code);
        Assert.Equal(ResultCode.Ok, tools.FaultInject(McpLevel.Admin, "db_fail", 1).Code);
        try
        {
            await b.Map.SendAsync(new CzPcPurchaseItemlistFrommc2
            {
                Aid = (uint)sLive.AccountId, UniqueId = (uint)venderId, Items = [new CzPurchaseItemFrommc { Count = 1, Index = 2 }],
            });
            Assert.Equal((byte)VendResult.NoSalesInfo, ZcPcPurchaseResultFrommc.Decode(await b.Map.ExpectAsync(ZcPcPurchaseResultFrommc.PacketId)).Result);
            Assert.DoesNotContain(await s.Map.DrainAsync(0.3), p => Id(p) == ZcDeleteitemFromMcstore2.PacketId);
            Assert.Equal(7, f.Server.Api.Inventory.Count(new CallContext(Caller.System, bCid), RedPotion).Value);
            Assert.Equal(3, f.Server.Api.Market.GetCart(new CallContext(Caller.System, sCid)).Value!.Items.Sum(i => i.Amount));
            Assert.Equal(800, f.Server.Api.Player.Get(new CallContext(Caller.System), bCid).Value!.Zeny);
            Assert.Empty(held.Own((await tools.DbDiffAsync(McpLevel.Observe, "m4_vend")).Value)); // rows of these characters only (DbDiffScope)
        }
        finally
        {
            held.Dispose(); // the saves held since QuietDbAsync go on
            tools.FaultClear(McpLevel.Admin);
            await new DbSnapshots(f.Db).DropAsync("m4_vend");
        }
        await s.Map.SendAsync(new CzReqClosestore());
        Assert.Equal((uint)sLive.Id, ZcDisappearEntry.Decode(await b.Map.ExpectAsync(ZcDisappearEntry.PacketId)).Gid);
    }

    [Fact]
    public async Task ABuyingStoreBuysFromASeller()
    {
        const int jellopy = 909; // Red Potion has no BuyingStore flag in the renewal item db, Jellopy has
        var (buyer, bCid, bLive) = await EnterAsync(150, 170);
        var (seller, sCid, _) = await EnterAsync(151, 170);
        await using var _b = buyer;
        await using var _s = seller;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, bCid), 1000).Ok);
        Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, bCid), new ItemAmount(jellopy, 1)).Ok); // one must be owned
        Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, sCid), new ItemAmount(jellopy, 5)).Ok);
        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        var open = f.Server.Api.Market.OpenBuyingStore(new CallContext(Caller.System, bCid), "Buying jellopy", 500, [new BuySlot(jellopy, 3, 20)]);
        Assert.True(open.Ok, $"buying store: {open.Code} {open.Value}");
        Assert.Equal((uint)bLive.AccountId, ZcBuyingStoreEntry.Decode(await seller.Map!.ExpectAsync(ZcBuyingStoreEntry.PacketId)).MakerAid);

        await seller.Map.SendAsync(new CzReqClickToBuyingStore { Aid = (uint)bLive.AccountId });
        var store = ZcAckItemlistBuyingStore.Decode(await seller.Map.ExpectAsync(ZcAckItemlistBuyingStore.PacketId));
        Assert.Equal((500u, (uint)jellopy, 3), (store.ZenyLimit, store.Items[0].ItemId, (int)store.Items[0].Amount));
        var index = f.Server.Api.Player.GetDetail(new CallContext(Caller.System), sCid).Value!.Items.First(i => i.ItemId == jellopy).Index;
        await seller.Map.SendAsync(new CzReqTradeBuyingStore
        {
            Aid = (uint)bLive.AccountId, StoreId = store.StoreId,
            Items = [new CzReqTradeBuyingStoreSub { Index = (short)(index + 2), ItemId = jellopy, Amount = 3 }],
        });
        var del = ZcItemDeleteBuyingStore.Decode(await seller.Map.ExpectAsync(ZcItemDeleteBuyingStore.PacketId));
        Assert.Equal((3, 20u), ((int)del.Amount, del.Price));
        Assert.Equal(3, (int)ZcUpdateItemFromBuyingStore2.Decode(await buyer.Map!.ExpectAsync(ZcUpdateItemFromBuyingStore2.PacketId)).Amount);
        Assert.Equal(4, ZcFailedTradeBuyingStoreToBuyer.Decode(await buyer.Map.ExpectAsync(ZcFailedTradeBuyingStoreToBuyer.PacketId)).Result); // all bought
        Assert.Equal(4, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @bCid AND container = 0 AND nameid = 909", new { bCid }));
        Assert.Equal(2, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @sCid AND container = 0 AND nameid = 909", new { sCid }));
        Assert.Equal(940, await ZenyAsync(bCid));
        Assert.Equal(60, await ZenyAsync(sCid));
        Assert.Equal(ResultCode.NotFound, f.Server.Api.Market.GetBuyingStore(new CallContext(Caller.System), bCid).Code); // closed
    }

    private static CzReqWriteMail2 MailPacket(string receiver, string sender, string title, string text, long zeny)
    {
        // the encoder writes Titlelength and TextcontentsLength from the texts, each with its NUL
        return new CzReqWriteMail2
        {
            ReceiveName = Fixed(receiver), SenderName = Fixed(sender), Zeny = zeny,
            Title = Encoding.Latin1.GetBytes(title), Text = Encoding.Latin1.GetBytes(text),
        };
    }

    private static byte[] Fixed(string s) => Encoding.Latin1.GetBytes(s);

    private async Task WriteAsync(TestClient a, int aCid, string to)
    {
        await a.Map!.SendAsync(new CzReqOpenWriteMail { ReceiveName = Fixed(to) });
        Assert.Equal(1, ZcAckOpenWriteMail.Decode(await a.Map.ExpectAsync(ZcAckOpenWriteMail.PacketId)).Result);
        await a.Map.SendAsync(new CzReqAddItemToMail { Index = (ushort)(PotionIndex(aCid) + 2), Count = 2 });
        var ack = ZcAckAddItemRodex.Decode(await a.Map.ExpectAsync(ZcAckAddItemRodex.PacketId));
        Assert.Equal((0, (uint)RedPotion, 2), ((int)ack.Result, ack.ItemId, (int)ack.Count));
        await a.Map.SendAsync(MailPacket(to, a.Name!, "Potions", "For you", 100));
    }

    [Fact]
    public async Task AMailCarriesAnAttachmentAndAFailedSendLosesNothing()
    {
        var tools = Tools(out var log);
        using var __ = log;
        var (a, aCid, aLive) = await EnterAsync(150, 160);
        var (b, bCid, bLive) = await EnterAsync(160, 160);
        await using var _a = a;
        await using var _b = b;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.System, aCid), 10_000).Ok);
        var held = await f.QuietDbAsync(aCid, bCid);

        // a failed write first: the sender keeps everything and no mail exists
        Assert.Equal(ResultCode.Ok, (await tools.DbSnapshotAsync(McpLevel.Admin, "m4_mail")).Code);
        Assert.Equal(ResultCode.Ok, tools.FaultInject(McpLevel.Admin, "db_fail", 1).Code);
        try
        {
            await WriteAsync(a, aCid, bLive.Character.Name);
            Assert.Equal((sbyte)MailSendResult.Failed, ZcWriteMailResult.Decode(await a.Map!.ExpectAsync(ZcWriteMailResult.PacketId)).Result);
            Assert.Equal(5, f.Server.Api.Inventory.Count(new CallContext(Caller.System, aCid), RedPotion).Value);
            Assert.Equal(10_000, f.Server.Api.Player.Get(new CallContext(Caller.System), aCid).Value!.Zeny);
            Assert.Empty(held.Own((await tools.DbDiffAsync(McpLevel.Observe, "m4_mail")).Value)); // rows of these characters only (DbDiffScope)
        }
        finally
        {
            held.Dispose(); // the saves held since QuietDbAsync go on
            tools.FaultClear(McpLevel.Admin);
            await new DbSnapshots(f.Db).DropAsync("m4_mail");
        }

        // mail_delay (1000 ms) after the failed send (sd->cansendmail_tick): end it instead of sleeping on the wall clock
        await aLive.Map!.Actor.Ask(() => MailState.Of(aLive).CanSendTick = 0);
        await WriteAsync(a, aCid, bLive.Character.Name);
        Assert.Equal(0, ZcWriteMailResult.Decode(await a.Map!.ExpectAsync(ZcWriteMailResult.PacketId)).Result);
        var mailId = await CountAsync("SELECT id FROM mail WHERE dest_id = @bCid", new { bCid });
        Assert.Equal(2, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE mail_id = @mailId AND container = 4", new { mailId }));
        Assert.Equal(3, await PotionsAsync(aCid, 0));
        Assert.Equal(10_000 - 100 - 2 - 2500, await ZenyAsync(aCid));

        // the receiver sees the icon, opens the box, takes the items and the zeny
        // the first icon packet is the empty inbox loaded at login (result 0); then the new mail lights it
        while (ZcNotifyUnreadmail.Decode(await b.Map!.ExpectAsync(ZcNotifyUnreadmail.PacketId)).Result != 1) { }
        await b.Map.SendAsync(new CzOpenMailbox2());
        Assert.NotEmpty(ZcAckMailList3.Decode(await b.Map.ExpectAsync(ZcAckMailList3.PacketId)).Entries);
        await b.Map.SendAsync(new CzReqReadMail { OpenType = 0, MailId = mailId });
        var read = ZcAckReadRodex.Decode(await b.Map.ExpectAsync(ZcAckReadRodex.PacketId));
        Assert.Equal((100L, 1), (read.Zeny, (int)read.ItemCount));
        await b.Map.SendAsync(new CzReqItemFromMail { MailId = mailId });
        Assert.Equal(0, ZcAckItemFromMail.Decode(await b.Map.ExpectAsync(ZcAckItemFromMail.PacketId)).Result);
        await b.Map.SendAsync(new CzReqZenyFromMail { MailId = mailId });
        Assert.Equal(0, ZcAckZenyFromMail.Decode(await b.Map.ExpectAsync(ZcAckZenyFromMail.PacketId)).Result);
        Assert.Equal(7, await PotionsAsync(bCid, 0));
        Assert.Equal(100, await ZenyAsync(bCid));
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM item WHERE mail_id = @mailId", new { mailId }));
        await b.Map.SendAsync(new CzReqDeleteMail { OpenType = 0, MailId = mailId });
        Assert.Equal(mailId, ZcAckDeleteMail.Decode(await b.Map.ExpectAsync(ZcAckDeleteMail.PacketId)).MailId);
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM mail WHERE id = @mailId", new { mailId }));
    }

    [Fact]
    public async Task TheBuyingStoreLicenceOpensTheSetupWindowAwayFromNpcs()
    {
        // buyingstore 2 (Buy_Market_Permit2): buyingstore_setup sends ZC_OPEN_BUYING_STORE with the slot count; the
        // acceptance run found the script command missing, so the licence was used up for nothing.
        var (b, bCid, _) = await EnterAsync(165, 165);
        await using var _b = b; // logs out at the end (local batch 35: the full run left these characters online)
        var bctx = new CallContext(Caller.System, bCid);
        var r = f.Server.Api.Market.SetupBuyingStore(bctx, 2);
        Assert.Equal((true, 0), (r.Ok, r.Value));
        Assert.Equal(2, ZcOpenBuyingStore.Decode(await b.Map!.ExpectAsync(ZcOpenBuyingStore.PacketId)).Count);
    }

    [Fact]
    public async Task TheShopSearchFindsAFarShopAndOpensItRemotely()
    {
        // a vendor at a price no other test uses, so the search finds exactly this shop
        var (s, sCid, sLive) = await EnterAsync(150, 150);
        await using var _s = s;
        var sctx = new CallContext(Caller.System, sCid);
        Assert.True(f.Server.Api.Market.SetCart(sctx, 1, requireSkill: false).Ok);
        await s.Map!.ExpectAsync(ZcInventoryStart.PacketId);
        await s.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(sCid) + 2), Count = 3 });
        await s.Map.ExpectAsync(ZcAddItemToCart.PacketId);
        Assert.True(f.Server.Api.Market.OpenVending(sctx, "Searched", [new VendSlot(0, 3, 7_777)]).Ok);
        var venderId = f.Server.Api.Market.GetVending(new CallContext(Caller.System), sCid).Value!.VenderId;

        var (b, bCid, _) = await EnterAsync(170, 170); // out of sight
        await using var _b = b;
        var bctx = new CallContext(Caller.System, bCid);
        Assert.Equal(ResultCode.InvalidArgument, f.Server.Api.Market.OpenSearchStore(bctx, 3, 1, "nowhere").Code);
        Assert.True(f.Server.Api.Market.OpenSearchStore(bctx, 3, 1, "prontera").Ok);
        var open = ZcOpenSearchStoreInfo.Decode(await b.Map!.ExpectAsync(ZcOpenSearchStoreInfo.PacketId));
        Assert.Equal((1, 3), ((int)open.Effect, (int)open.RemainingUses));

        await b.Map.SendAsync(new CzSearchStoreInfo
        {
            SearchType = 0, MinPrice = 7_777, MaxPrice = 7_777, ItemsCount = 1, CardsCount = 0,
            Entries = [new CzSearchStoreInfoItem { ItemId = RedPotion }],
        });
        var ack = ZcSearchStoreInfoAck.Decode(await b.Map.ExpectAsync(ZcSearchStoreInfoAck.PacketId));
        var hit = Assert.Single(ack.Items);
        Assert.Equal(((uint)sLive.AccountId, (uint)venderId, 3, 2), (hit.Aid, hit.StoreId, (int)hit.Amount, (int)ack.UsesCount));

        // the remote effect opens the shop although it is out of sight
        await b.Map.SendAsync(new CzSsilistItemClick { Aid = hit.Aid, StoreId = hit.StoreId, ItemId = RedPotion });
        var list = ZcPcPurchaseItemlistFrommc.Decode(await b.Map.ExpectAsync(ZcPcPurchaseItemlistFrommc.PacketId));
        Assert.Equal((uint)venderId, list.VenderId);
        await b.Map.SendAsync(new CzCloseSearchStoreInfo());
    }

    [Fact]
    public async Task NoUseCartStopsCartMovesOnTheMap()
    {
        var (c, cid, _) = await EnterAsync(140, 140);
        await using var _c = c;
        var ctx = new CallContext(Caller.System, cid);
        Assert.True(f.Server.Api.Market.SetCart(ctx, 1, requireSkill: false).Ok);
        await c.Map!.ExpectAsync(ZcInventoryStart.PacketId);
        var sys = new CallContext(Caller.System);
        Assert.True(f.Server.Api.World.SetMapFlag(sys, "prontera", Core.World.MapFlags.NoUseCart, 1).Ok);
        try
        {
            await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 1 });
            var got = await c.Map.DrainAsync(1.5); // the cart move is dropped (clif_parse_PutItemToCart, clif.cpp:12592: MF_NOUSECART)
            Assert.DoesNotContain(got, p => Id(p) == ZcAddItemToCart.PacketId);
            Assert.Equal(0, await PotionsAsync(cid, MarketStore.CartContainer));
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(sys, "prontera", Core.World.MapFlags.NoUseCart, 0).Ok);
        }
    }
}
