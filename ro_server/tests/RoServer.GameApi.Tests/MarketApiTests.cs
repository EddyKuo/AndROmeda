// A1 contract tests for the Market group (GameApi/Market.cs): every result code of the cart, vending, buying store,
// mail and refine operations, through GameApiFacade with the in-memory market store.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class MarketApiTests : IDisposable
{
    private const int RedPotion = 501, Jellopy = 909, Knife = 1201;
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static CallContext Sys(Player p) => new(Caller.System, p.CharId);

    [Fact]
    public void CartOperationsReportEveryOutcome()
    {
        var p = _w.AddPlayer("Cart");
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(RedPotion, 5)).Ok);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Market.GetCart(ctx with { Subject = 0 }).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Market.SetCart(ctx, 14).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.SetCart(ctx, 1).Code); // no MC_PUSHCART
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.SetCart(ctx, 0).Code); // no cart to remove
        Assert.Equal(ResultCode.Ok, _w.Api.Market.SetCart(ctx, 1, requireSkill: false).Code);
        var index = p.Inventory.Single(i => i.NameId == RedPotion).Index;
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.PutInCart(ctx, index, 6).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Market.PutInCart(ctx, index, 5).Code);
        var cart = _w.Api.Market.GetCart(ctx).Value!;
        Assert.Equal((1, 5, 80000), (cart.Type, cart.Items.Single().Amount, cart.MaxWeight));
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.TakeFromCart(ctx, 7, 1).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Market.TakeFromCart(ctx, 0, 2).Code);
        Assert.Equal(3, _w.Api.Market.GetCart(ctx).Value!.Items.Single().Amount);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Market.SetCart(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), 0).Code);
    }

    [Fact]
    public void VendingOpensReadsAndCloses()
    {
        var p = _w.AddPlayer("Vendor");
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(RedPotion, 5)).Ok);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Market.OpenVending(ctx, "", [new VendSlot(0, 1, 1)]).Code);
        var noCart = _w.Api.Market.OpenVending(ctx, "Shop", [new VendSlot(0, 1, 1)]);
        Assert.Equal((ResultCode.Unavailable, 2), (noCart.Code, noCart.Value));
        Assert.True(_w.Api.Market.SetCart(ctx, 1, requireSkill: false).Ok);
        Assert.True(_w.Api.Market.PutInCart(ctx, p.Inventory.Single(i => i.NameId == RedPotion).Index, 5).Ok);
        var bad = _w.Api.Market.OpenVending(ctx, "Shop", [new VendSlot(3, 1, 1)]);
        Assert.Equal((ResultCode.Unavailable, 5), (bad.Code, bad.Value));
        Assert.Equal(ResultCode.Ok, _w.Api.Market.OpenVending(ctx, "Shop", [new VendSlot(0, 2, 50)]).Code);
        var shop = _w.Api.Market.GetVending(ctx, p.CharId).Value!;
        Assert.Equal(("Shop", 2, 50), (shop.Title, shop.Items.Single().Amount, shop.Items.Single().Price));
        Assert.Equal(ResultCode.Ok, _w.Api.Market.CloseVending(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.CloseVending(ctx).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.GetVending(ctx, p.CharId).Code);
    }

    [Fact]
    public void BuyingStoreOpensReadsAndCloses()
    {
        var p = _w.AddPlayer("Buyer");
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Player.AddZeny(ctx, 1000).Ok);
        var notOwned = _w.Api.Market.OpenBuyingStore(ctx, "Buy", 100, [new BuySlot(Jellopy, 2, 10)]);
        Assert.Equal((ResultCode.Unavailable, 5), (notOwned.Code, notOwned.Value)); // at least one must be owned
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(Jellopy, 1)).Ok);
        Assert.Equal(ResultCode.Ok, _w.Api.Market.OpenBuyingStore(ctx, "Buy", 100, [new BuySlot(Jellopy, 2, 10)]).Code);
        var store = _w.Api.Market.GetBuyingStore(ctx, p.CharId).Value!;
        Assert.Equal(("Buy", 100, Jellopy), (store.Title, store.ZenyLimit, store.Items.Single().ItemId));
        Assert.Equal(ResultCode.Ok, _w.Api.Market.CloseBuyingStore(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Market.CloseBuyingStore(ctx).Code);
    }

    [Fact]
    public async Task InboxListsMailsSentToTheSubject()
    {
        var from = _w.AddPlayer("MailFrom");
        var to = _w.AddPlayer("MailTo", x: 150, y: 180);
        Assert.True(_w.Api.Player.AddZeny(Sys(from), 5000).Ok);
        Assert.True(_w.Api.Inventory.Give(Sys(from), new ItemAmount(RedPotion, 3)).Ok);
        var map = _w.World.Map("prontera")!;
        var sent = await map.Actor.Ask(() =>
        {
            Mail.BeginWrite(from, "MailTo"u8.ToArray());
            Mail.Attach(_w.World, from, from.Inventory.Single(i => i.NameId == RedPotion).Index + 2, 2);
            return Mail.Send(_w.World, from, "MailTo", "Hi"u8.ToArray(), "Text"u8.ToArray(), 0, 0);
        });
        Assert.Equal(MailSendResult.Success, sent);
        var inbox = _w.Api.Market.Inbox(TestWorld.Npc(to)).Value!;
        var m = Assert.Single(inbox);
        Assert.Equal(("MailFrom", "Hi", 2), (m.Sender, m.Title, m.Items.Single().Amount));
        Assert.Empty(_w.Api.Market.Inbox(TestWorld.Npc(from)).Value!);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Market.Inbox(new CallContext(Caller.McpTool(McpLevel.Observe), to.CharId)).Code);
    }

    [Fact]
    public async Task RefineOperationsWorkOnTheWornItem()
    {
        var p = _w.AddPlayer("Smith");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.GetEquip(ctx, EquipSlots.HandR).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.RefineSuccess(ctx, EquipSlots.HandR, 1).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.RefineFail(ctx, EquipSlots.HandR).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.RefineDowngrade(ctx, EquipSlots.HandR, 1).Code);
        Assert.Equal(0, _w.Api.Market.RefineChance(ctx, EquipSlots.HandR, false).Value);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(Knife, 1)).Ok);
        var map = _w.World.Map("prontera")!;
        Assert.True(await map.Actor.Ask(() => InventoryOps.Equip(p, _w.World.Data, p.Inventory.Single(i => i.NameId == Knife).Index, (uint)Core.Data.EquipPos.HandR)));
        var e = _w.Api.Market.GetEquip(ctx, EquipSlots.HandR).Value!;
        Assert.Equal((Knife, "Knife", 0, true), (e.ItemId, e.Name, e.Refine, e.Refineable));
        Assert.Equal(100, _w.Api.Market.RefineChance(ctx, EquipSlots.HandR, false).Value);
        Assert.Equal(3, _w.Api.Market.RefineSuccess(ctx, EquipSlots.HandR, 3).Value);
        Assert.Equal(2, _w.Api.Market.RefineDowngrade(ctx, EquipSlots.HandR, 1).Value);
        Assert.Equal(ResultCode.Ok, _w.Api.Market.RefineFail(ctx, EquipSlots.HandR).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Market.GetEquip(ctx, EquipSlots.HandR).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Market.OpenRefineUi(ctx).Code);
        Assert.True(RefineState.Of(p).UiOpen);
    }
}
