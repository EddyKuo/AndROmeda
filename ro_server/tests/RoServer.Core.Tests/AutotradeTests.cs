// @autotrade (Items/Autotrade.cs): the refusals and what starting does, a buyer emptying an offline shop, the
// SC_AUTOTRADE timeout, the vendings row a save writes and the shop that opens again from it.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class AutotradeTests
{
    private const int RedPotion = 501, Knife = 1201;

    private static Player Seller(MarketEnv env, out FakeClient client, params (int ItemId, int Amount)[] items)
    {
        var p = env.AddPlayer(5, 5, out client, zeny: 100);
        p.Skills[Vending.SkillVending] = 10;
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1, requireSkill: false)));
        foreach (var (id, amount) in items)
        {
            var it = env.Give(p, id, amount);
            Assert.True(env.Run(() => Cart.Put(env.World, p, it.Index, amount)));
        }
        client.Clear();
        return p;
    }

    private static int Open(MarketEnv env, Player p, params (int CartIndex, int Amount, int Price)[] items) =>
        env.Run(() => Vending.OpenShop(env.World, p, Encoding.Latin1.GetBytes("Shop"), items.Select(i => (i.CartIndex + 2, i.Amount, i.Price)).ToList(), requirePrevend: false));

    [Fact]
    public void AutotradeNeedsAShopALivingCharacterAndTheMapFlagSetting()
    {
        var env = new MarketEnv();
        var p = Seller(env, out var client, (RedPotion, 5));
        Assert.Equal(549, env.Run(() => Autotrade.Start(env.Map, p, 0))); // You should have a shop open to use @autotrade.
        Assert.Equal(0, Open(env, p, (0, 5, 10)));
        env.World.MapFlags.Values[("test", MapFlags.Autotrade)] = 1; // at_mapflag no: a map with the flag refuses
        Assert.Equal(1179, env.Run(() => Autotrade.Start(env.Map, p, 0)));
        env.World.MapFlags.Values.Clear();
        p.Character.Hp = 10;
        env.Run(() => RoServer.Core.Battle.Combat.StatusDamage(env.Map, p, p, 10, 0));
        Assert.True(p.IsDead);
        Assert.Equal(1180, env.Run(() => Autotrade.Start(env.Map, p, 0)));
        Assert.False(Autotrade.IsOn(p));
        Assert.False(client.Disconnected);
    }

    [Fact]
    public void StartingTellsTheClientAndClosesItsConnection()
    {
        var env = new MarketEnv(BattleConfig.FromValues(new Dictionary<string, int> { ["at_monsterignore"] = 1, ["at_timeout"] = 2 }), statusChanges: true);
        var p = Seller(env, out var client, (RedPotion, 5));
        Assert.Equal(0, Open(env, p, (0, 5, 10)));
        Assert.Equal(0, env.Run(() => Autotrade.Start(env.Map, p, 5)));
        Assert.True(Autotrade.IsOn(p));
        Assert.Single(client.Of<ScNotifyBan>(), b => b.ErrorCode == 15);
        Assert.True(client.Disconnected);
        Assert.NotEqual(0, ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockImmune); // at_monsterignore
        Assert.Equal(Sc.Autotrade, env.Data.StatusChanges.IdOf("Autotrade"));
        var sc = p.Sc.Get(Sc.Autotrade);
        Assert.NotNull(sc);
        Assert.Equal(env.Map.Now + 2 * 60000, sc.EndTick); // min(5, at_timeout 2) minutes
    }

    [Fact]
    public void TheTimeoutClosesTheShopAndTheCharacterLeaves()
    {
        var env = new MarketEnv(BattleConfig.FromValues(new Dictionary<string, int> { ["at_timeout"] = 1 }), statusChanges: true);
        var p = Seller(env, out var client, (RedPotion, 5));
        Assert.Equal(0, Open(env, p, (0, 5, 10)));
        Assert.Equal(0, env.Run(() => Autotrade.Start(env.Map, p, 0)));
        var offline = new FakeClient();
        p.ReplaceClient(offline); // MapServer keeps the character with a client that sends nowhere
        ((ManualClock)env.World.Clock).Advance(60_000);
        env.Map.Actor.Pump();
        Assert.False(Vending.IsOpen(p));
        Assert.False(Autotrade.IsOn(p));
        Assert.True(offline.Disconnected); // map_quit
    }

    [Fact]
    public void ABuyerEmptyingAnOfflineShopClosesItAndTheVendorLeaves()
    {
        var env = new MarketEnv();
        var seller = Seller(env, out _, (RedPotion, 4));
        Assert.Equal(0, Open(env, seller, (0, 4, 10)));
        Assert.Equal(0, env.Run(() => Autotrade.Start(env.Map, seller, 0)));
        var offline = new FakeClient();
        seller.ReplaceClient(offline);
        var buyer = env.AddPlayer(7, 5, out var bc, 1000);
        var uid = VendingState.Of(seller).VenderId;
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, uid, [(3, 2)])));
        Assert.True(Vending.IsOpen(seller)); // one left
        Assert.False(offline.Disconnected);
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, uid, [(1, 2)])));
        Assert.Equal(4, buyer.Inventory.Where(i => i.NameId == RedPotion).Sum(i => i.Amount));
        Assert.Equal(100 + 40, seller.Character.Zeny);
        Assert.False(Vending.IsOpen(seller));
        Assert.True(offline.Disconnected);
        Assert.Contains(bc.Of<ZcDisappearEntry>(), d => d.Gid == (uint)seller.Id); // the board goes
    }

    [Fact]
    public void TheSavedRowHasTheShopTheCartRowsAndWhatIsLeft()
    {
        var env = new MarketEnv();
        var p = Seller(env, out _, (RedPotion, 5), (Knife, 1));
        Assert.Null(env.Run(() => Autotrade.Capture(p, env.Map))); // no shop: the rows are deleted
        Assert.Equal(0, Open(env, p, (1, 1, 500), (0, 3, 10)));
        p.SetDirection(Dir.West, 1);
        var shop = env.Run(() => Autotrade.Capture(p, env.Map))!;
        Assert.Equal((VendingState.Of(p).VenderId, p.AccountId, p.CharId, "test", 5, 5, 0), (shop.Id, shop.AccountId, shop.CharId, shop.Map, shop.X, shop.Y, shop.Autotrade));
        Assert.Equal("Shop", Encoding.Latin1.GetString(shop.Title));
        Assert.Equal(((int)Dir.West, 1), (shop.BodyDirection, shop.HeadDirection));
        var cart = CartState.Of(p).Items;
        Assert.Equal(
            [new AutotradeItem(0, cart.Single(i => i.NameId == Knife).DbId, 1, 500), new AutotradeItem(1, cart.Single(i => i.NameId == RedPotion).DbId, 3, 10)],
            shop.Items);
        Assert.All(shop.Items, i => Assert.NotEqual(0, i.CartDbId));

        // sold out entries are not written
        var buyer = env.AddPlayer(7, 5, out _, 1000);
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, p.Id, VendingState.Of(p).VenderId, [(3, 2)])));
        Assert.Equal(0, env.Run(() => Autotrade.Start(env.Map, p, 0)));
        shop = env.Run(() => Autotrade.Capture(p, env.Map))!;
        Assert.Equal(1, shop.Autotrade);
        Assert.Equal([Knife], shop.Items.Select(i => cart.Single(c => c.DbId == i.CartDbId).NameId));
    }

    [Fact]
    public void AStoredShopOpensAgainFromItsCartRows()
    {
        var env = new MarketEnv();
        var p = Seller(env, out var client, (RedPotion, 5), (Knife, 1));
        var cart = CartState.Of(p).Items;
        var potion = cart.Single(i => i.NameId == RedPotion);
        var knife = cart.Single(i => i.NameId == Knife);
        var stored = new AutotradeShop(77, p.AccountId, p.CharId, "M", "test", 5, 5, Encoding.Latin1.GetBytes("Back"), 6, 2, 1, 1,
            [new AutotradeItem(0, potion.DbId, 4, 20), new AutotradeItem(1, knife.DbId, 3, 900), new AutotradeItem(2, 999_999, 1, 1)]);
        var viewer = env.AddPlayer(7, 5, out var vc);
        Assert.Equal(0, env.Run(() => Autotrade.Reopen(env.World, env.Map, p, stored)));
        var st = VendingState.Of(p);
        Assert.True(st.Open);
        Assert.Equal("Back", Encoding.Latin1.GetString(st.Title));
        // the unknown cart row is dropped; a knife is not stackable: one
        Assert.Equal([new VendEntry(potion.Index, 4, 20), new VendEntry(knife.Index, 1, 900)], st.Entries);
        Assert.True(Autotrade.IsOn(p));
        Assert.Equal((Dir.East, 2), (p.Dir, p.HeadDir)); // body_direction 6
        Assert.Single(vc.Of<ZcStoreEntry>(), e => e.MakerAid == (uint)p.AccountId);
        Assert.Single(vc.Of<ZcChangeDirection>(), d => d.SrcId == (uint)p.Id && d.Dir == 6);
        Assert.Equal(1, AutotradeState.Of(p).Sit);

        // nothing to sell: vending_openvending fails (3) and the caller lets the character leave
        var q = Seller(env, out _, (RedPotion, 1));
        Assert.Equal(3, env.Run(() => Autotrade.Reopen(env.World, env.Map, q, stored with { Items = [new AutotradeItem(0, 123_456, 1, 1)] })));
        Assert.False(VendingState.Of(q).Open);
    }

    [Fact]
    public void TheFeatureSettingsOverrideTheStoredLook()
    {
        var shop = new AutotradeShop(1, 2, 3, "F", "test", 1, 1, [], 6, 2, 0, 1, []);
        var defaults = Autotrade.WithOverrides(shop, BattleConfig.FromValues(new Dictionary<string, int>()));
        Assert.Equal((4, 0, 1), (defaults.BodyDirection, defaults.HeadDirection, defaults.Sit)); // feature.conf defaults
        var keep = Autotrade.WithOverrides(shop, BattleConfig.FromValues(new Dictionary<string, int>
        {
            ["feature.autotrade_direction"] = -1, ["feature.autotrade_head_direction"] = -1, ["feature.autotrade_sit"] = -1,
        }));
        Assert.Equal((6, 2, 0), (keep.BodyDirection, keep.HeadDirection, keep.Sit));
    }

    private const int Jellopy = 909;

    [Fact]
    public void ABuyingStoreIsCapturedAndOpensAgainFromItsRow()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out _, zeny: 1000);
        env.Give(buyer, Jellopy, 1); // at least one must be owned
        Assert.Null(Autotrade.CaptureBuyingStore(buyer, env.Map));
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "Buying"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
        AutotradeState.Of(buyer).Flags = Autotrade.On;
        var row = env.Run(() => Autotrade.CaptureBuyingStore(buyer, env.Map))!;
        Assert.Equal((BuyingStoreState.Of(buyer).BuyerId, 500, 1, "test", 5, 5), (row.Id, row.Limit, row.Autotrade, row.Map, row.X, row.Y));
        Assert.Equal([new AutotradeBuyingItem(0, Jellopy, 3, 10)], row.Items);

        // the server starts again: the stored row opens the store (buyingstore_reopen) with the feature.autotrade_* looks
        env.Run(() => BuyingStore.Close(buyer));
        var stored = Autotrade.WithOverrides(row, env.Data.Battle);
        Assert.Equal((4, 0, 1), (stored.BodyDirection, stored.HeadDirection, stored.Sit));
        Assert.Equal(0, env.Run(() => Autotrade.ReopenBuying(env.World, env.Map, buyer, stored)));
        Assert.True(BuyingStoreState.Of(buyer).Open);
        Assert.Equal((500, 3), (BuyingStoreState.Of(buyer).ZenyLimit, BuyingStoreState.Of(buyer).Items.Single().Amount));
        Assert.Equal(Dir.South, buyer.Dir); // feature.autotrade_direction 4
        Assert.True(Autotrade.IsOn(buyer));
    }

    [Fact]
    public void ABuyingAutotraderThatCannotBuyMoreLeaves()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out var offline, zeny: 1000);
        env.Give(buyer, Jellopy, 1);
        var seller = env.AddPlayer(6, 5, out _);
        var jellopy = env.Give(seller, Jellopy, 5);
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "Buying"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
        AutotradeState.Of(buyer).Flags = Autotrade.On;
        var id = BuyingStoreState.Of(buyer).BuyerId;
        Assert.Equal(0, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, id, [(jellopy.Index + 2, Jellopy, 2)])));
        Assert.False(offline.Disconnected); // still buying
        Assert.Equal(0, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, id, [(jellopy.Index + 2, Jellopy, 1)])));
        Assert.False(BuyingStoreState.Of(buyer).Open);
        Assert.True(offline.Disconnected); // buyingstore.cpp:501-504 map_quit
        Assert.Null(Autotrade.CaptureBuyingStore(buyer, env.Map)); // the rows go with the save
    }
}
