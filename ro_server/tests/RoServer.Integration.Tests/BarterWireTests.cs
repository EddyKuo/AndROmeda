// Barter shops over a real socket and PostgreSQL: the Pet Groomer in prontera (npc/re/merchants/pet_groomer.txt) runs
// callshop "barter_Pet_Groomer" (npc/re/merchants/barters/Pet_Groomer.yml, an extended barter), the client exchanges
// and closes the window; table barter (db/migrations/0020_barter.sql) keeps rows through NpcBarterStore.
using RoServer.Core.Data;
using RoServer.Core.Economy;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class BarterWireTests(ServerFixture f)
{
    private const int Apple = 512, AnimalBlood = 702, MonsterJuice = 626;

    [Fact]
    public async Task ThePetGroomerOpensItsBarterAndExchanges()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 218, 208);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        var groomer = f.Server.World.Npcs.OnMap("prontera").Single(n => n.ExName == "Pet Groomer#prt");
        var barter = f.Server.World.Npcs.ByExName("barter_Pet_Groomer")!;
        Assert.Equal((NpcSubtype.Barter, true), (barter.Subtype, barter.Spawn.Barter!.Extended));
        var sys = new CallContext(Caller.System, cid);
        Assert.True(f.Server.Api.Inventory.Give(sys, new ItemAmount(Apple, 2)).Ok);
        Assert.True(f.Server.Api.Inventory.Give(sys, new ItemAmount(AnimalBlood, 1)).Ok);
        await c.Map!.DrainAsync(0.3);

        // mes, next, select 2 ("Exchange Q-Pet Related Supplies."), close2, then callshop
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)groomer.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)groomer.Id });
        await c.Map.ExpectAsync(ZcMenuList.PacketId);
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)groomer.Id, Choice = 2 });
        await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)groomer.Id });
        var open = ZcNpcExpandedBarterMarketIteminfo.Decode(await c.Map.ExpectAsync(ZcNpcExpandedBarterMarketIteminfo.PacketId));
        Assert.Equal(open.Items.Count, open.ItemsCount);
        var juice = open.Items[0];
        Assert.Equal((MonsterJuice, uint.MaxValue, 0u), ((int)juice.ItemId, juice.Amount, juice.Zeny));
        Assert.Equal([(Apple, 2u), (AnimalBlood, 1u)], juice.Currencies.Select(x => ((int)x.ItemId, x.Amount)));

        // one Monster Juice for 2 apples and an animal blood
        await c.Map.SendAsync(new CzNpcExpandedBarterMarketPurchase
        {
            Items = [new CzNpcExpandedBarterMarketPurchaseSub { ItemId = MonsterJuice, ShopIndex = 0, Amount = 1 }],
        });
        Assert.Equal(0, ZcPcPurchaseResult.Decode(await c.Map.ExpectAsync(ZcPcPurchaseResult.PacketId)).Result);
        var counts = await live.Map!.Actor.Ask(() => (
            live.Inventory.Where(i => i.NameId == Apple).Sum(i => i.Amount),
            live.Inventory.Where(i => i.NameId == AnimalBlood).Sum(i => i.Amount),
            live.Inventory.Where(i => i.NameId == MonsterJuice).Sum(i => i.Amount)));
        Assert.Equal((0, 0, 1), counts);

        // nothing left to give: PURCHASE_FAIL_GOODS; then the window closes and a purchase gets no answer
        await c.Map.SendAsync(new CzNpcExpandedBarterMarketPurchase
        {
            Items = [new CzNpcExpandedBarterMarketPurchaseSub { ItemId = MonsterJuice, ShopIndex = 0, Amount = 1 }],
        });
        Assert.Equal(NpcBarter.FailGoods, ZcPcPurchaseResult.Decode(await c.Map.ExpectAsync(ZcPcPurchaseResult.PacketId)).Result);
        await c.Map.SendAsync(new CzNpcExpandedBarterMarketClose());
        await c.Map.SendAsync(new CzNpcExpandedBarterMarketPurchase
        {
            Items = [new CzNpcExpandedBarterMarketPurchaseSub { ItemId = MonsterJuice, ShopIndex = 0, Amount = 1 }],
        });
        var after = await c.Map.DrainAsync(0.5);
        Assert.DoesNotContain(after, p => BitConverter.ToUInt16(p, 0) == ZcPcPurchaseResult.PacketId);
        Assert.Equal(0, NpcPlayerState.Of(live).ShopId);
    }

    [Fact]
    public async Task TableBarterKeepsTheStockRows()
    {
        var store = f.Server.World.BarterShops!;
        await store.SaveAsync(new BarterStockRow("it_barter_test", 3, 40));
        await store.SaveAsync(new BarterStockRow("it_barter_test", 3, 39)); // REPLACE
        await store.SaveAsync(new BarterStockRow("it_barter_test", 4, 70_000)); // above SMALLINT UNSIGNED
        Assert.Equal([new BarterStockRow("it_barter_test", 3, 39), new BarterStockRow("it_barter_test", 4, 70_000)],
            (await store.LoadAllAsync()).Where(r => r.Name == "it_barter_test"));
        await store.DeleteAsync("it_barter_test", 3);
        await store.DeleteAsync("it_barter_test", 4);
        Assert.DoesNotContain(await store.LoadAllAsync(), r => r.Name == "it_barter_test");
    }

    [Fact]
    public void EveryRenewalBarterHasAnNpc()
    {
        var data = f.Server.World.Data.Barters;
        Assert.True(data.Count > 100);
        foreach (var b in data.All)
        {
            var nd = f.Server.World.Npcs.ByExName(b.Name);
            Assert.NotNull(nd);
            Assert.Equal(NpcSubtype.Barter, nd.Subtype);
        }
        Assert.Equal(BarterDb.FakeNpc, f.Server.World.Npcs.ByExName("Gemstone_Bagger")!.Class);
    }
}
