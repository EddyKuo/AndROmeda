// Marketshop and cashshop NPCs (Core/Economy/NpcShops.cs, NpcMarket.cs), npcshopupdate's stock, and setunitdata
// on an NPC whose map is not loaded yet (OnInit of eden_market.txt, Extended_Ammunition.txt ...).
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class NpcMarketShopTests : IDisposable
{
    private readonly TestWorld _w = new();

    public void Dispose() => _w.Dispose();

    private Npc AddShop(string exName, NpcShopType type, string map, params NpcShopItem[] items)
    {
        var nd = _w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Shop, ShopType = type, Map = map, X = 157, Y = 191, Name = System.Text.Encoding.Latin1.GetBytes(exName),
            ExName = exName, Class = map == "-" ? -1 : 100, Shop = items,
        });
        _w.World.Map(map)?.Actor.Ask(() => 0).Wait(); // AddNpc posts the placement to the map
        return nd;
    }

    private List<IPacket> Sent(Player p) =>
        _w.World.Map("prontera")!.Actor.Ask(() => { lock (((FakeClient)p.Client).Sent) return ((FakeClient)p.Client).Sent.ToList(); }).GetAwaiter().GetResult();

    private T OnMap<T>(Func<Core.World.MapInstance, T> job) =>
        _w.World.Map("prontera")!.Actor.Ask(() => job(_w.World.Map("prontera")!)).GetAwaiter().GetResult();

    [Fact]
    public async Task MarketshopStockIsUpdatedBoughtAndWritten()
    {
        var store = new MemoryMarketShopStore();
        _w.World.MarketShops = store;
        var p = _w.AddPlayer("Mkt1");
        p.Character.Zeny = 100_000;
        var ctx = TestWorld.Npc(p);
        var nd = AddShop("para_test", NpcShopType.MarketShop, "-", new NpcShopItem(501, 50, 10), new NpcShopItem(502, 200, -1));

        // npcshopupdate "para_test",501,0,5: the price stays, the stock is 5 and the row is written
        Assert.True(_w.Api.Unit.ShopUpdate(ctx, "para_test", 501, 0, 5).Ok);
        await NpcMarket.FlushAsync(_w.World);
        Assert.Equal(new MarketShopRow("para_test", 501, 50, 5, 0), (await store.LoadAllAsync()).Single());

        var opened = _w.Api.Unit.CallShop(ctx, "para_test", 0);
        Assert.True(opened.Ok);
        Assert.False(opened.Value); // a marketshop does not set sd->state.callshop (script.cpp:18203-18215)
        var open = Sent(p).OfType<ZcNpcMarketOpen>().Single();
        Assert.Equal([(501u, 5u), (502u, uint.MaxValue)], open.Items.Select(i => (i.ItemId, i.Qty)));
        Assert.True(TradeState.Of(p).Trading);

        Assert.Equal(PurchaseResult.Succeed, OnMap(m => NpcShops.MarketPurchase(m, p, [(501, 3)])));
        Assert.Equal(2, nd.Shop[0].Qty);
        Assert.Equal(100_000 - 150, p.Character.Zeny);
        await NpcMarket.FlushAsync(_w.World);
        Assert.Equal(2, (await store.LoadAllAsync()).Single(r => r.ItemId == 501).Amount);
        var ack = Sent(p).OfType<ZcNpcMarketPurchaseResult>().Last();
        Assert.Equal((0, 501u, 3, 50u), (ack.Result, ack.Items.Single().ItemId, (int)ack.Items.Single().Qty, ack.Items.Single().Price));

        // more than the stock: failed, nothing changed
        Assert.Equal(PurchaseResult.FailCount, OnMap(m => NpcShops.MarketPurchase(m, p, [(501, 3)])));
        Assert.Equal(2, nd.Shop[0].Qty);
        Assert.Equal(0xFFFF, Sent(p).OfType<ZcNpcMarketPurchaseResult>().Last().Result);

        OnMap(_ => { NpcShops.MarketClosed(p); return 0; });
        Assert.False(TradeState.Of(p).Trading);

        // npcshopdelitem deletes the row of a marketshop item
        Assert.True(_w.Api.Unit.ShopDelete(ctx, "para_test", [501]).Ok);
        await NpcMarket.FlushAsync(_w.World);
        Assert.DoesNotContain(await store.LoadAllAsync(), r => r.ItemId == 501);
    }

    /// <summary>
    /// pc_close_npc (pc.cpp:9746) clears npc_shopid; the marketshop's trading flag and the barter flags go too, so a player
    /// raised where they died can talk to an NPC again (code review R8-4b; 426 §7).
    /// </summary>
    [Theory]
    [InlineData("market")]
    [InlineData("barter")]
    [InlineData("shop")]
    public void DyingClosesTheShopWindows(string kind)
    {
        var p = _w.AddPlayer("Die" + kind);
        var st = NpcPlayerState.Of(p);
        switch (kind)
        {
            case "market":
                AddShop("die_market", NpcShopType.MarketShop, "-", new NpcShopItem(501, 50, 5));
                Assert.True(_w.Api.Unit.CallShop(TestWorld.Npc(p), "die_market", 0).Ok);
                Assert.True(TradeState.Of(p).Trading);
                break;
            case "barter":
                (st.ShopId, st.BarterOpen, st.BarterExtendedOpen) = (12345, true, true);
                break;
            default:
                AddShop("die_shop", NpcShopType.Shop, "-", new NpcShopItem(501, 50, -1));
                Assert.True(_w.Api.Unit.CallShop(TestWorld.Npc(p), "die_shop", 0).Ok);
                break;
        }
        Assert.NotEqual(0, st.ShopId);
        Assert.True(OnMap(_ => NpcClick.CantAct2(p)));
        OnMap(m => { Core.Battle.Combat.PcDead(m, p, null); return 0; });
        Assert.Equal((0, false, false, false), (st.ShopId, st.BarterOpen, st.BarterExtendedOpen, TradeState.Of(p).Trading));
        Assert.False(OnMap(_ => NpcClick.CantAct2(p)));
    }

    [Fact] // the dealers of Lasagna sell and buy with callshop "tool_shop_lasagna",2, a shop without a map
    public void AFloatingShopBuysFromThePlayer()
    {
        var p = _w.AddPlayer("Float1");
        AddShop("float_shop", NpcShopType.Shop, "-", new NpcShopItem(501, 50, -1));
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(501, 3)).Ok);
        var zeny = p.Character.Zeny;
        Assert.True(_w.Api.Unit.CallShop(TestWorld.Npc(p), "float_shop", 2).Ok);
        var row = Sent(p).OfType<ZcPcSellItemlist>().Last().Items.Single();
        Assert.Equal(0, OnMap(m => NpcShop.HandleSell(m, p, [(row.Index, 3)])));
        Assert.Equal(zeny + 3 * (long)row.Overcharge, p.Character.Zeny);
    }

    [Fact] // a trade between players is not a shop window: its flag stays
    public void ClosingTheShopWindowsLeavesATradeAlone()
    {
        var p = _w.AddPlayer("DieTrade");
        (TradeState.Of(p).Trading, TradeState.Of(p).PartnerId) = (true, 99);
        OnMap(m => { NpcShops.CloseWindows(m, p); return 0; });
        Assert.True(TradeState.Of(p).Trading);
    }

    /// <summary>
    /// Two lines of one limited item that together exceed the stock: rathena pays, gives the first line and then stops
    /// (npc.cpp:2898-2905); here the stock is checked for the whole list before anything is paid (刻意不同).
    /// </summary>
    [Fact]
    public void MarketshopLinesOfOneItemOverTheStockChangeNothing()
    {
        var p = _w.AddPlayer("Mkt3");
        p.Character.Zeny = 100_000;
        var nd = AddShop("para_dup", NpcShopType.MarketShop, "-", new NpcShopItem(501, 50, 5));
        Assert.True(_w.Api.Unit.CallShop(TestWorld.Npc(p), "para_dup", 0).Ok);

        Assert.Equal(PurchaseResult.FailCount, OnMap(m => NpcShops.MarketPurchase(m, p, [(501, 3), (501, 3)])));
        Assert.Equal(5, nd.Shop[0].Qty);
        Assert.Equal(100_000, p.Character.Zeny);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == 501);
        Assert.Empty(Sent(p).OfType<ZcItemPickupAck>());
        Assert.Equal(0xFFFF, Sent(p).OfType<ZcNpcMarketPurchaseResult>().Last().Result);

        // within the stock both lines are sold
        Assert.Equal(PurchaseResult.Succeed, OnMap(m => NpcShops.MarketPurchase(m, p, [(501, 2), (501, 3)])));
        Assert.Equal(0, nd.Shop[0].Qty);
        Assert.Equal(5, p.Inventory.Where(i => i.NameId == 501).Sum(i => i.Amount));
    }

    [Fact]
    public void MarketshopOutOfStockDoesNotOpen()
    {
        var p = _w.AddPlayer("Mkt2");
        AddShop("para_empty", NpcShopType.MarketShop, "-", new NpcShopItem(501, 50, 0));
        Assert.Equal(ResultCode.Unavailable, _w.Api.Unit.CallShop(TestWorld.Npc(p), "para_empty", 0).Code); // msg 534
        Assert.Empty(Sent(p).OfType<ZcNpcMarketOpen>());
        Assert.NotEmpty(Sent(p).OfType<ZcNpcChat>());
    }

    [Fact]
    public async Task StockKeptInTheMarketTableWinsAtStart()
    {
        var store = new MemoryMarketShopStore();
        await store.SaveAsync(new MarketShopRow("para_keep", 501, 60, 7, 0));
        await store.SaveAsync(new MarketShopRow("para_keep", 503, 60, 7, 0)); // not sold any more: deleted
        await store.SaveAsync(new MarketShopRow("para_gone", 501, 60, 7, 0)); // no such NPC: deleted
        _w.World.MarketShops = store;
        var nd = AddShop("para_keep", NpcShopType.MarketShop, "-", new NpcShopItem(501, 50, 10), new NpcShopItem(502, 200, -1));
        var log = new List<string>();
        await NpcMarket.StartAsync(_w.World, log.Add);
        await NpcMarket.FlushAsync(_w.World);
        Assert.Equal((60, 7), (nd.Shop[0].Price, nd.Shop[0].Qty));
        var rows = await store.LoadAllAsync();
        Assert.Equal([("para_keep", 501, 7), ("para_keep", 502, -1)], rows.Select(r => (r.Name, r.ItemId, r.Amount)).OrderBy(r => r.ItemId));
        Assert.Contains(log, l => l.Contains("NPC 'para_gone' not found"));
        Assert.Contains(log, l => l.Contains("does not sell item 503"));
    }

    [Fact]
    public void CashshopListsAndSellsForCashPoints()
    {
        var p = _w.AddPlayer("Cash1");
        var nd = AddShop("cash_test", NpcShopType.CashShop, "prontera", new NpcShopItem(501, 100), new NpcShopItem(502, 0));
        OnMap(_ => { AccountPoints.Of(_w.World, p).Cash = 1000; AccountPoints.Of(_w.World, p).Kafra = 30; return 0; });
        Assert.True(OnMap(m => NpcClick.Click(m, p, nd)));
        var list = Sent(p).OfType<ZcPcCashPointItemlist>().Single();
        Assert.Equal((1000u, 30u, 2), (list.CashPoints, list.KafraPoints, list.Items.Count));

        // 3 potions for 300: 30 Kafra points, 270 cash
        Assert.Equal(CashShopAck.None, OnMap(m => NpcShops.CashShopBuy(m, p, 30, [(501, 3)])));
        Assert.Equal((730, 0), OnMap(_ => (AccountPoints.Of(_w.World, p).Cash, AccountPoints.Of(_w.World, p).Kafra)));
        Assert.Equal(3, p.Inventory.Where(i => i.NameId == 501).Sum(i => i.Amount));
        Assert.Equal((730u, (ushort)0), (Sent(p).OfType<ZcPcCashPointUpdate>().Last().CashPoints, Sent(p).OfType<ZcPcCashPointUpdate>().Last().Error));

        Assert.Equal(CashShopAck.ItemId, OnMap(m => NpcShops.CashShopBuy(m, p, 0, [(502, 1)]))); // price 0
        Assert.Equal(CashShopAck.Money, OnMap(m => NpcShops.CashShopBuy(m, p, 0, [(501, 8)])));
        Assert.Equal(730, OnMap(_ => AccountPoints.Of(_w.World, p).Cash));
        // the buy/sell menu is for NPCTYPE_SHOP only
        Assert.False(OnMap(m => NpcShop.SelectDealType(m, p, nd.Id, 0)));
    }

    [Fact]
    public void SetunitdataOnAnNpcOfAMapNotLoaded()
    {
        // rathena loads every map: OnInit's setunitdata getnpcid(0),UNPC_GROUP_ID,12 works on any NPC (script.cpp:19980-20160)
        var p = _w.AddPlayer("Far2");
        var nd = _w.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "izlude", X = 120, Y = 120,
            Name = System.Text.Encoding.Latin1.GetBytes("Far"), ExName = "Far#unloaded2", Class = 100,
        });
        Assert.Null(nd.Map);
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Unit.SetData(ctx, nd.Id, ScriptUnits.UnpcGroupId, 12, null).Ok);
        Assert.True(_w.Api.Unit.SetData(ctx, nd.Id, ScriptUnits.UnpcClass, 4_000, null).Ok);
        Assert.True(_w.Api.Unit.SetData(ctx, nd.Id, ScriptUnits.UnpcX, 130, null).Ok);
        Assert.True(_w.Api.Unit.SetData(ctx, nd.Id, ScriptUnits.UnpcLookDir, 10, null).Ok);
        Assert.Equal((12, 4_000, 130, 2), (nd.UnitGroupId, nd.Class, nd.X, (int)nd.Dir));
        var data = _w.Api.Unit.GetData(ctx, nd.Id).Value!;
        Assert.Equal(12, data.Fields.Single(f => f.Index == ScriptUnits.UnpcGroupId).Value);
    }
}
