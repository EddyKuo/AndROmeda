// Cart, vending, buying store, mail and refining (Items/Cart.cs, Vending.cs, BuyingStore.cs, Mail.cs, Refine.cs)
// on a test map with the in-memory market store: the moves, the zeny with the vending tax, the packets, and that a
// failed write (MemoryMarketStore.BeforeCommit throwing, the M4-2 seam) leaves every player as before.
using RoServer.Core.Primitives;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Tests.Pets;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MarketEnv
{
    private static int _nextAid = 2_600_000;

    public MarketEnv(BattleConfig? battle = null, bool statusChanges = false, ItemDb? items = null)
    {
        var d = TestData.Data();
        Data = new GameData
        {
            Items = items ?? d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = battle ?? d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            StatusChanges = statusChanges ? SkillData_.StatusChanges : new StatusDb(),
        };
        World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        Store = new MemoryMarketStore(World.OnlineByName);
        World.Market = Store;
        Map = World.Map("test")!;
        Map.Random = new LowRandom();
        Map.Actor.Pump();
    }

    public GameData Data { get; }
    public GameWorld World { get; }
    public MapInstance Map { get; }
    public MemoryMarketStore Store { get; }

    private readonly List<FakeClient> _clients = [];

    /// <summary>Runs on the map queue, then encodes every packet sent so far (a field too long for the wire throws).</summary>
    public void Run(Action a)
    {
        Map.Actor.Post(a);
        Map.Actor.Pump();
        foreach (var c in _clients)
            foreach (var packet in c.Sent.ToList()) packet.Encode();
    }

    public T Run<T>(Func<T> f)
    {
        T result = default!;
        Run(() => { result = f(); });
        return result;
    }

    public Player AddPlayer(int x, int y, out FakeClient client, int zeny = 0)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        _clients.Add(client);
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "M" + aid, Class = 5, BaseLevel = 50, JobLevel = 40,
            LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100, Zeny = zeny, Str = 50,
        };
        var p = new Player(client, aid, 0, row);
        p.Status = Data.Status.Calc(p);
        Assert.True(World.TryAddOnline(p));
        Run(() => Map.Add(p));
        client.Clear();
        return p;
    }

    public InventoryItem Give(Player p, int itemId, int amount = 1)
    {
        Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, Data, new InventoryItem { NameId = itemId, Identify = true }, amount)));
        return p.Inventory.Last(i => i.NameId == itemId);
    }

    public void FailWrites() => Store.BeforeCommit = (_, _) => throw new InvalidOperationException("injected");
}

public sealed class MarketTests
{
    private const int RedPotion = 501, Jellopy = 909, Knife = 1201, Phracon = 1010;

    private static int Count(Player p, int itemId) => p.Inventory.Where(i => i.NameId == itemId).Sum(i => i.Amount);

    private static Player Merchant(MarketEnv env, int x, int y, out FakeClient client, int zeny = 0)
    {
        var p = env.AddPlayer(x, y, out client, zeny);
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1, requireSkill: false)));
        client.Clear();
        return p;
    }

    [Fact]
    public void CartNeedsPushCartExceptForGmAndSendsItsListOnce()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        Assert.False(env.Run(() => Cart.Set(env.World, p, 1))); // no MC_PUSHCART
        p.Skills[Cart.SkillPushCart] = 1;
        Assert.True(env.Run(() => Cart.Set(env.World, p, 2)));
        Assert.Single(client.Of<ZcInventoryStart>(), s => s.InvType == 1);
        // twice on the first cart of a session: status_calc_cart_weight (CALCWT_CARTSTATE) sees cart_weight_max go from 0
        // to 80000 (max_cart_weight times 10, battle.cpp:8971) (status.cpp:3741-3742), then pc_setcart sends SP_CARTINFO (pc.cpp:11287)
        var counts = client.Of<ZcNotifyCartitemCountinfo>().ToList();
        Assert.Equal(2, counts.Count);
        var count = counts[^1];
        Assert.Equal((0, 100, 80000), ((int)count.CurCount, (int)count.MaxCount, count.MaxWeight));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), s => s.Index == Cart.EfstOnPushCart && s.Val1 == 2);
        Assert.Equal(2, env.Store.LoadCart(p.CharId).Type); // the type is written
        client.Clear();
        Assert.True(env.Run(() => Cart.Set(env.World, p, 3)));
        Assert.Empty(client.Of<ZcInventoryStart>()); // the list goes only the first time
        Assert.True(env.Run(() => Cart.Remove(env.World, p)));
        Assert.Single(client.Of<ZcCartoff>());
        Assert.Equal(0, env.Store.LoadCart(p.CharId).Type);
    }

    // clif_parse_RemoveOption (clif.cpp:12622-12634): the falcon goes first, the cart with the next press
    [Fact]
    public void TheOffButtonReleasesTheFalconBeforeTheCart()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out _);
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1, requireSkill: false)));
        p.Character.Option |= UnitOption.OptionFalcon;
        Assert.True(env.Run(() => Cart.Remove(env.World, p)));
        Assert.Equal(0, p.Character.Option & UnitOption.OptionFalcon);
        Assert.True(p.Sc.Has(Status.Sc.PushCart));
        Assert.True(env.Run(() => Cart.Remove(env.World, p)));
        Assert.False(p.Sc.Has(Status.Sc.PushCart));
    }

    [Fact]
    public void PutAndTakeMoveItemsBetweenInventoryAndCart()
    {
        var env = new MarketEnv();
        var p = Merchant(env, 5, 5, out var client);
        var potion = env.Give(p, RedPotion, 5);
        client.Clear();
        Assert.True(env.Run(() => Cart.Put(env.World, p, potion.Index, 3)));
        Assert.Equal(2, Count(p, RedPotion));
        var inCart = Assert.Single(CartState.Of(p).Items);
        Assert.Equal((RedPotion, 3, 0), (inCart.NameId, inCart.Amount, inCart.Index));
        Assert.NotEqual(0, inCart.DbId); // written at once
        Assert.Equal(3 * env.Data.Items.Get(RedPotion)!.Weight, CartState.Of(p).Weight);
        var added = client.Of<ZcAddItemToCart>().Single();
        Assert.Equal((2, 3, (uint)RedPotion), ((int)added.Index, added.Amount, added.ItemId));
        Assert.Equal(3, env.Store.LoadCart(p.CharId).Items.Sum(i => i.Amount));

        client.Clear();
        Assert.True(env.Run(() => Cart.Take(env.World, p, 0, 1)));
        Assert.Equal(3, Count(p, RedPotion));
        Assert.Equal(2, CartState.Of(p).Items.Single().Amount);
        Assert.Single(client.Of<ZcDeleteItemFromCart>(), d => d.Index == 2 && d.Amount == 1);
        Assert.False(env.Run(() => Cart.Take(env.World, p, 0, 5))); // more than there is
    }

    [Fact]
    public void AFailedCartWriteLeavesInventoryAndCartAsBefore()
    {
        var env = new MarketEnv();
        var p = Merchant(env, 5, 5, out var client);
        var potion = env.Give(p, RedPotion, 5);
        client.Clear();
        env.FailWrites();
        Assert.False(env.Run(() => Cart.Put(env.World, p, potion.Index, 3)));
        Assert.Equal(5, Count(p, RedPotion));
        Assert.Empty(CartState.Of(p).Items);
        Assert.Equal(0, CartState.Of(p).Weight);
        Assert.Empty(client.Of<ZcAddItemToCart>()); // nothing of the change reached the client
        Assert.Empty(client.Of<ZcDeleteItemFromBody>());
        Assert.Empty(env.Store.LoadCart(p.CharId).Items);
    }

    /// <summary>
    /// skill_vending (skills/merchant/skill_vending.cpp:19-32): a cart item without a database id makes the cart save first;
    /// the window opens when the save is back, after ZC_CARTOFF and the cart list (intif.cpp:3516-3523). A saved cart
    /// opens it at once.
    /// </summary>
    [Fact]
    public void VendingSavesANewCartBeforeTheWindowOpens()
    {
        var env = new MarketEnv();
        var seller = Merchant(env, 5, 5, out var sc, zeny: 100);
        var potion = env.Give(seller, RedPotion, 10);
        Assert.True(env.Run(() => Cart.Put(env.World, seller, potion.Index, 10)));
        foreach (var it in CartState.Of(seller).Items) it.DbId = 0; // not written yet
        Action? pending = null;
        env.World.SaveThen = (p, map, then) =>
        {
            foreach (var it in CartState.Of(p).Items) it.DbId = 900 + it.Index; // what the write gives back
            pending = then;
        };
        sc.Clear();
        env.Run(() => Vending.Prepare(seller, 5));
        Assert.Empty(sc.Of<ZcOpenstore>());
        Assert.NotNull(pending);
        env.Run(pending!);
        var order = sc.Sent.Select(x => x.GetType()).Where(t => t == typeof(ZcCartoff) || t == typeof(ZcOpenstore)).ToList();
        Assert.Equal([typeof(ZcCartoff), typeof(ZcOpenstore)], order);
        Assert.Equal(7, sc.Of<ZcOpenstore>().Single().Num);

        // now every cart item has its id: no save
        env.Run(() => Vending.Close(seller));
        pending = null;
        sc.Clear();
        env.Run(() => Vending.Prepare(seller, 5));
        Assert.Null(pending);
        Assert.Single(sc.Of<ZcOpenstore>());
    }

    private static (Player Seller, Player Buyer, FakeClient SellerClient, FakeClient BuyerClient) Shop(MarketEnv env, int price, int buyerZeny)
    {
        var seller = Merchant(env, 5, 5, out var sc, zeny: 100);
        var potion = env.Give(seller, RedPotion, 10);
        Assert.True(env.Run(() => Cart.Put(env.World, seller, potion.Index, 10)));
        var buyer = env.AddPlayer(7, 5, out var bc, buyerZeny);
        sc.Clear();
        Assert.Equal(0, env.Run(() => Vending.OpenShop(env.World, seller, Encoding.Latin1.GetBytes("Potions"), [(2, 6, price)], requirePrevend: false)));
        Assert.Single(sc.Of<ZcAckOpenstore2>(), a => a.Result == 0);
        Assert.Single(bc.Of<ZcStoreEntry>(), e => e.MakerAid == (uint)seller.AccountId); // the board around
        return (seller, buyer, sc, bc);
    }

    [Fact]
    public void ABuyerPaysTheVendorAndGetsTheItems()
    {
        var env = new MarketEnv();
        var (seller, buyer, sc, bc) = Shop(env, 100, 1000);
        Assert.True(env.Run(() => Vending.ListRequest(env.Map, buyer, seller.Id)));
        var list = bc.Of<ZcPcPurchaseItemlistFrommc>().Single();
        Assert.Equal((uint)VendingState.Of(seller).VenderId, list.VenderId);
        Assert.Equal((6, 100u, 2), (list.Items[0].Amount, list.Items[0].Price, (int)list.Items[0].Index));

        var r = env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, VendingState.Of(seller).VenderId, [(4, 2)]));
        Assert.Equal(VendResult.Success, r);
        Assert.Equal((600, 500), (buyer.Character.Zeny, seller.Character.Zeny)); // under vending_tax_min: no tax
        Assert.Equal(4, Count(buyer, RedPotion));
        Assert.Equal(6, CartState.Of(seller).Items.Single().Amount);
        Assert.Equal(2, VendingState.Of(seller).Entries.Single().Amount);
        var report = sc.Of<ZcDeleteitemFromMcstore2>().Single();
        Assert.Equal((2, 4, (uint)buyer.CharId, 400), ((int)report.Index, (int)report.Amount, report.BuyerCid, report.Zeny));
        Assert.Equal(6, env.Store.LoadCart(seller.CharId).Items.Sum(i => i.Amount));

        // the rest: more than is left is out of stock, the shop id must match
        Assert.Equal(VendResult.OutOfStock, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, VendingState.Of(seller).VenderId, [(3, 2)])));
        Assert.Equal(VendResult.StoreIncorrect, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, 999, [(1, 2)])));
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, VendingState.Of(seller).VenderId, [(2, 2)])));
        Assert.Empty(VendingState.Of(seller).Entries);
    }

    [Fact]
    public void VendingTaxAppliesFromTheMinimum()
    {
        var env = new MarketEnv();
        var (seller, buyer, _, _) = Shop(env, 100_000_000, 200_000_000);
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, VendingState.Of(seller).VenderId, [(1, 2)])));
        Assert.Equal(100_000_000, buyer.Character.Zeny);
        Assert.Equal(100 + 95_000_000, seller.Character.Zeny); // vending_tax 500 = 5 %
    }

    [Fact]
    public void AFailedVendingWriteChangesNeitherSide()
    {
        var env = new MarketEnv();
        var (seller, buyer, sc, bc) = Shop(env, 100, 1000);
        bc.Clear();
        env.FailWrites();
        Assert.Equal(VendResult.NoSalesInfo, env.Run(() => Vending.Purchase(env.World, env.Map, buyer, seller.Id, VendingState.Of(seller).VenderId, [(4, 2)])));
        Assert.Equal((1000, 100), (buyer.Character.Zeny, seller.Character.Zeny));
        Assert.Equal(0, Count(buyer, RedPotion));
        Assert.Equal(10, CartState.Of(seller).Items.Single().Amount);
        Assert.Equal(6, VendingState.Of(seller).Entries.Single().Amount);
        Assert.Empty(sc.Of<ZcDeleteitemFromMcstore2>());
        Assert.Empty(bc.Of<ZcItemPickupAck>());
        Assert.Single(bc.Of<ZcPcPurchaseResultFrommc>(), x => x.Result == (byte)VendResult.NoSalesInfo);
    }

    [Fact]
    public void AVendorDoesNotWalkAndClosesWhenLeaving()
    {
        var env = new MarketEnv();
        var (seller, _, _, bc) = Shop(env, 100, 0);
        Assert.False(env.Run(() => env.Map.WalkTo(seller, 10, 10)));
        bc.Clear();
        env.Run(() => env.Map.Remove(seller, VanishType.Retired));
        Assert.False(VendingState.Of(seller).Open);
        Assert.Single(bc.Of<ZcDisappearEntry>());
    }

    /// <summary>
    /// buyingstore_create (buyingstore.cpp:117, 160, 205, 218): the uint32 weight starts at sd->weight, adds the wanted
    /// items and goes through pc_getpercentweight (Status/WeightStatus.Percent): max(max_weight, 1).
    /// </summary>
    [Fact]
    public void ABuyingStoreChecksTheWeightWithPcGetpercentweight()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out var bc, zeny: 100_000);
        env.Give(buyer, Jellopy, 1);
        var own = buyer.Status.Weight; // a Jellopy (weight 10)
        buyer.Status.MaxWeight = 0; // rathena divides by 1: (10 + 10) * 100 >= 90
        Assert.Equal(7, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "x"u8.ToArray(), [(Jellopy, 1, 10)], requireSetup: false)));
        var fail = bc.Of<ZcFailedOpenBuyingStoreToBuyer>().Last();
        Assert.Equal(BuyingStore.FailCreateOverweight, fail.Result);
        Assert.Equal((uint)(own + 10), fail.Weight);
        buyer.Status.MaxWeight = (own + 30) * 10 / 9 + 1; // just under 90% with three more
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "x"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
    }

    [Fact]
    public void ABuyingStoreBuysUntilItHasEverything()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out var bc, zeny: 1000);
        env.Give(buyer, Jellopy, 1); // at least one must be owned
        var seller = env.AddPlayer(6, 5, out var sc);
        var jellopy = env.Give(seller, Jellopy, 5);
        Assert.Equal(1, env.Run(() => BuyingStore.Create(env.World, buyer, 2000, true, "x"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false))); // over the zeny
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "Buying"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
        Assert.Single(sc.Of<ZcBuyingStoreEntry>());
        Assert.True(env.Run(() => BuyingStore.OpenList(env.World, env.Map, seller, buyer.Id)));
        var store = sc.Of<ZcAckItemlistBuyingStore>().Single();
        Assert.Equal((500u, (uint)Jellopy, 3), (store.ZenyLimit, store.Items[0].ItemId, (int)store.Items[0].Amount));

        Assert.Equal(BuyingStore.FailSellerCount, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, (int)store.StoreId, [(jellopy.Index + 2, Jellopy, 4)])));
        Assert.Equal(0, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, (int)store.StoreId, [(jellopy.Index + 2, Jellopy, 2)])));
        Assert.Equal((3, 3, 980, 20), (Count(buyer, Jellopy), Count(seller, Jellopy), buyer.Character.Zeny, seller.Character.Zeny));
        Assert.Single(sc.Of<ZcItemDeleteBuyingStore>(), d => d.Amount == 2 && d.Price == 10);
        Assert.Single(bc.Of<ZcUpdateItemFromBuyingStore2>(), u => u.ZenyLimit == 480 && u.Amount == 2);
        Assert.True(BuyingStoreState.Of(buyer).Open);

        Assert.Equal(0, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, (int)store.StoreId, [(jellopy.Index + 2, Jellopy, 1)])));
        Assert.Single(bc.Of<ZcFailedTradeBuyingStoreToBuyer>(), f => f.Result == BuyingStore.FailBuyerNoItems);
        Assert.False(BuyingStoreState.Of(buyer).Open); // everything was bought
        Assert.Single(sc.Of<ZcDisappearBuyingStoreEntry>());
    }

    [Fact]
    public void AFailedBuyingStoreWriteChangesNothing()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out _, zeny: 1000);
        env.Give(buyer, Jellopy, 1);
        var seller = env.AddPlayer(6, 5, out var sc);
        var jellopy = env.Give(seller, Jellopy, 5);
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "Buying"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
        env.FailWrites();
        Assert.Equal(BuyingStore.FailSellerFailed, env.Run(() => BuyingStore.Trade(env.World, env.Map, seller, buyer.Id, BuyingStoreState.Of(buyer).BuyerId, [(jellopy.Index + 2, Jellopy, 2)])));
        Assert.Equal((1, 5, 1000, 0), (Count(buyer, Jellopy), Count(seller, Jellopy), buyer.Character.Zeny, seller.Character.Zeny));
        Assert.Equal((3, 500), (BuyingStoreState.Of(buyer).Items.Single().Amount, BuyingStoreState.Of(buyer).ZenyLimit));
        Assert.Empty(sc.Of<ZcItemDeleteBuyingStore>());
    }

    private static long _tick = 100_000; // past mail_delay for every send

    private static MailSendResult SendMail(MarketEnv env, Player from, Player to, InventoryItem item, int amount, int zeny)
    {
        Assert.True(env.Run(() => Mail.BeginWrite(from, Encoding.Latin1.GetBytes(to.Character.Name))));
        Assert.Equal(MailAttachResult.Success, env.Run(() => Mail.Attach(env.World, from, item.Index + 2, amount)));
        return env.Run(() => Mail.Send(env.World, from, to.Character.Name, "Hello"u8.ToArray(), "Body"u8.ToArray(), zeny, Interlocked.Add(ref _tick, 2000)));
    }

    [Fact]
    public void AMailCarriesItemsAndZenyToTheReceiver()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out var fc, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out var tc);
        var potion = env.Give(from, RedPotion, 5);
        Assert.Equal(MailSendResult.Success, SendMail(env, from, to, potion, 2, 1000));
        // 1000 zeny + 2 % fee + 2500 for the attachment
        Assert.Equal(10_000 - 1000 - 20 - 2500, from.Character.Zeny);
        Assert.Equal(3, Count(from, RedPotion));
        Assert.Single(fc.Of<ZcDeleteItemFromBody>(), d => d.Index == potion.Index + 2 && d.Count == 2); // pc_delitem type 0 (mail.cpp:76)
        Assert.Single(fc.Of<ZcWriteMailResult>(), r => r.Result == 0);
        var stored = Assert.Single(env.Store.All());
        Assert.Equal((to.CharId, 1000, 2), (stored.DestId, stored.Zeny, stored.Items.Single().Amount));
        Assert.NotEqual(0, stored.Items.Single().DbId);

        env.Map.Actor.Pump(); // the receiver is told (intif_parse_Mail_new)
        Assert.Contains(tc.Of<ZcNotifyUnreadmail>(), n => n.Result == 1);
        Assert.Single(MailState.Of(to).Inbox);
        Assert.True(env.Run(() => Mail.Read(env.World, to, stored.Id)));
        var read = tc.Of<ZcAckReadRodex>().Single();
        Assert.Equal((1000L, 1), (read.Zeny, (int)read.ItemCount));
        Assert.Equal(MailStatus.Read, env.Store.All().Single().Status);
        Assert.False(env.Run(() => Mail.Delete(env.World, to, stored.Id))); // attachments first

        Assert.Equal(0, env.Run(() => Mail.GetAttachment(env.World, to, stored.Id, zeny: false)));
        Assert.Equal(2, Count(to, RedPotion));
        Assert.Equal(0, env.Run(() => Mail.GetAttachment(env.World, to, stored.Id, zeny: true)));
        Assert.Equal(1000, to.Character.Zeny);
        Assert.Equal(-1, env.Run(() => Mail.GetAttachment(env.World, to, stored.Id, zeny: true))); // nothing left
        var after = env.Store.All().Single();
        Assert.Equal((0, 0), (after.Zeny, after.Items.Count));
        Assert.True(env.Run(() => Mail.Delete(env.World, to, stored.Id)));
        Assert.Empty(env.Store.All());
    }

    [Fact]
    public void AReadMailCarriesTheWholeBodyAndOneNul()
    {
        // clif_Mail_read (clif.cpp:16385-16397): TextcontentsLength is strlen + 1 and the body is copied with its NUL.
        // The acceptance run thought "hello by mail" lost its last letter; the packet is 0x0b63 (38) on both servers.
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out _, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out var tc);
        Assert.True(env.Run(() => Mail.BeginWrite(from, Encoding.Latin1.GetBytes(to.Character.Name))));
        Assert.Equal(MailSendResult.Success, env.Run(() => Mail.Send(env.World, from, to.Character.Name, "acceptance"u8.ToArray(),
            "hello by mail"u8.ToArray(), 100, Interlocked.Add(ref _tick, 2000))));
        var stored = Assert.Single(env.Store.All());
        Assert.Equal("hello by mail"u8.ToArray(), stored.Body);
        env.Map.Actor.Pump();
        Assert.True(env.Run(() => Mail.Read(env.World, to, stored.Id)));
        var read = tc.Of<ZcAckReadRodex>().Single();
        Assert.Equal(14, read.TextLength);
        Assert.Equal("hello by mail"u8.ToArray(), read.Text);
        Assert.Equal(0, read.Encode()[24 + 13]); // the NUL TextLength counts
        Assert.Equal(24 + 14, read.Encode().Length);
    }

    [Fact]
    public void AFailedMailWriteKeepsTheAttachmentsWithTheSender()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out var fc, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out _);
        var potion = env.Give(from, RedPotion, 5);
        env.FailWrites();
        Assert.Equal(MailSendResult.Failed, SendMail(env, from, to, potion, 2, 1000));
        Assert.Equal((10_000, 5), (from.Character.Zeny, Count(from, RedPotion)));
        Assert.Empty(env.Store.All());
        Assert.Single(fc.Of<ZcWriteMailResult>(), r => r.Result == (sbyte)MailSendResult.Failed);
        Assert.False(MailState.Of(from).Writing);
    }

    [Fact]
    public void AMailToNobodyFailsAndTooHeavyAttachmentsAreRefused()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out _, zeny: 10_000);
        var potion = env.Give(from, RedPotion, 5);
        Assert.True(env.Run(() => Mail.BeginWrite(from, "x"u8.ToArray())));
        Assert.Equal(MailAttachResult.Success, env.Run(() => Mail.Attach(env.World, from, potion.Index + 2, 1)));
        Assert.Equal(MailSendResult.FailedCheckName, env.Run(() => Mail.Send(env.World, from, "nobody here", "t"u8.ToArray(), [], 0, 0)));
        Assert.Equal(5, Count(from, RedPotion));
        var knives = env.Give(from, Knife, 1);
        Assert.False(env.Run(() => Mail.BeginWrite(from, "x"u8.ToArray()))); // still writing until the window is closed
        env.Run(() => Mail.CancelWrite(from));
        Assert.True(env.Run(() => Mail.BeginWrite(from, "x"u8.ToArray())));
        // mail_attachment_weight 2000 counts weight / 10: a knife (400) is 40
        Assert.Equal(MailAttachResult.Success, env.Run(() => Mail.Attach(env.World, from, knives.Index + 2, 1)));
        Assert.Equal(MailAttachResult.Error, env.Run(() => Mail.Attach(env.World, from, knives.Index + 2, 1))); // not stackable twice
    }

    [Fact]
    public void LongNamesAndTitlesAreCutToTheirFieldsAsRathenaDoes()
    {
        // safestrncpy to NAME_LENGTH (24) / MESSAGE_SIZE (80): at most 23 / 79 bytes reach a text field.
        // MarketEnv.Run encodes every packet sent, so a field longer than the wire allows fails here.
        var env = new MarketEnv();
        var p = Merchant(env, 5, 5, out var client, zeny: 1000);
        var longName = Encoding.Latin1.GetBytes(new string('n', 40));
        Assert.True(env.Run(() => Mail.BeginWrite(p, longName)));
        Assert.Equal(23, client.Of<ZcAckOpenWriteMail>().Single().ReceiveName.Length);
        Assert.Null(env.Run(() => Mail.CheckReceiver(env.World, p, new string('x', 40))));
        Assert.Equal(23, client.Of<ZcCheckname>().Single().Name.Length);

        var potion = env.Give(p, RedPotion, 2);
        Assert.True(env.Run(() => Cart.Put(env.World, p, potion.Index, 2)));
        Assert.Equal(0, env.Run(() => Vending.OpenShop(env.World, p, Encoding.Latin1.GetBytes(new string('t', 120)), [(2, 1, 10)], requirePrevend: false)));
        Assert.Equal(79, VendingState.Of(p).Title.Length);
        env.Run(() => Vending.Close(p));

        env.Give(p, Jellopy, 1);
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, p, 100, true, Encoding.Latin1.GetBytes(new string('b', 120)), [(Jellopy, 1, 10)], requireSetup: false)));
        Assert.Equal(79, BuyingStoreState.Of(p).Title.Length);

        var knife = WornKnife(env, p, refine: 9);
        p.Character.Name = new string('k', 30); // longer than any real name: the refine broadcast still fits
        env.Run(() => Refine.Broadcast(env.World, p, Knife, 10, success: true));
    }

    [Fact]
    public void ShopsAndMailAreClosedOnFlaggedMaps()
    {
        var env = new MarketEnv();
        var p = Merchant(env, 5, 5, out var client, zeny: 1000);
        env.Give(p, Jellopy, 1);
        env.World.MapFlags.Values[("test", MapFlags.NoVending)] = 1;
        env.World.MapFlags.Values[("test", MapFlags.NoBuyingStore)] = 1;
        env.World.MapFlags.Values[("test", MapFlags.NoRodex)] = 1;
        Assert.Equal(1, env.Run(() => Vending.HandleOpen(env.World, p, "Shop"u8.ToArray(), true, [(2, 1, 10)])));
        Assert.Equal(3, env.Run(() => BuyingStore.Setup(env.World, p, 2)));
        Assert.Equal(3, env.Run(() => BuyingStore.Create(env.World, p, 100, true, "Buy"u8.ToArray(), [(Jellopy, 1, 10)])));
        Assert.True(env.Run(() => Mail.InvalidOperation(env.World, p)));
        Assert.Equal(4, client.Of<ZcNotifyPlayerchat>().Count()); // msg 276 three times, msg 796
        Assert.False(VendingState.Of(p).Open);
        Assert.False(BuyingStoreState.Of(p).Open);
        env.World.MapFlags.Values.Clear();
        Assert.False(env.Run(() => Mail.InvalidOperation(env.World, p)));
    }

    [Fact]
    public void PushingACartSlowsByMcPushCart()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out _);
        var speed = p.Status.Speed;
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1, requireSkill: false)));
        Assert.True(p.Sc.Has(Status.Sc.PushCart));
        Assert.Equal(speed + speed * 50 / 100, p.Status.Speed); // no MC_PUSHCART: +50 %
        p.Skills[Cart.SkillPushCart] = 5;
        Assert.True(env.Run(() => Cart.Set(env.World, p, 2)));
        Assert.Equal(2, p.Sc.Get(Status.Sc.PushCart)!.Val1);
        Assert.Equal(speed + speed * 25 / 100, p.Status.Speed); // 50 - 5 * 5
        Assert.True(env.Run(() => Cart.Remove(env.World, p)));
        Assert.False(p.Sc.Has(Status.Sc.PushCart));
        Assert.Equal(speed, p.Status.Speed);
        p.Skills[Cart.SkillPushCart] = 10;
        Assert.True(env.Run(() => Cart.Set(env.World, p, 3)));
        Assert.Equal(speed, p.Status.Speed); // level 10: no penalty and no recalc
    }

    [Fact]
    public void TheMailListHasRathenasEntryLayoutAndEveryTab()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out _, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out var tc);
        var potion = env.Give(from, RedPotion, 5);
        Assert.Equal(MailSendResult.Success, SendMail(env, from, to, potion, 1, 0));
        env.Map.Actor.Pump();
        tc.Clear();
        env.Run(() => Mail.Open(env.World, to, reload: true, openType: Mail.InboxReturned)); // every tab gets the whole list
        var list = tc.Of<ZcAckMailList3>().Single();
        // type, id, read, mail type, sender[24], expires, title length, "Hello\0" (clif.cpp:16190-16255, PACKETVER >= 20170419)
        var b = list.Encode();
        Assert.Equal(5 + 1 + 8 + 1 + 1 + 24 + 4 + 2 + 6, b.Length);
        var e = Assert.Single(list.Entries);
        Assert.Equal(Mail.InboxNormal, e.OpenType);
        Assert.Equal(Mail.InboxNormal, b[5]);
        Assert.InRange(BitConverter.ToInt32(b, 5 + 35), 15 * 24 * 60 * 60 - 5, 15 * 24 * 60 * 60); // mail_return_days 15
        Assert.Equal(6, BitConverter.ToInt16(b, 5 + 39));
        Assert.Equal("Hello\0", Encoding.Latin1.GetString(b, 5 + 41, 6));
        Assert.Equal("Hello", Encoding.Latin1.GetString(ZcAckMailList3.Decode(b).Entries.Single().Title));
    }

    [Fact]
    public void TheDailyMailCountStopsSending()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out var fc, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out _);
        var potion = env.Give(from, RedPotion, 5);
        // mail_refresh_remaining_amount reads the local date (date_get_dayofyear, tm_yday); read it on both sides of the
        // send so that a run across midnight still knows which day the count belongs to
        var dayBefore = DateTime.Now.DayOfYear - 1;
        Assert.Equal(MailSendResult.Success, SendMail(env, from, to, potion, 1, 0));
        var dayAfter = DateTime.Now.DayOfYear - 1;
        var count = from.Sc.Get(Mail.ScDailySendMailCnt)!;
        Assert.Contains(count.Val1, new[] { dayBefore, dayAfter });
        Assert.Equal(1, count.Val2);
        Assert.Contains(fc.Of<ZcMsgStateChange3>(), s => s.Index == Mail.EfstDailySendMailCnt && s.Val2 == 1);
        count.Val2 = 100; // mail_daily_count
        Assert.Equal(MailSendResult.FailedCount, SendMail(env, from, to, potion, 1, 0));
        Assert.Equal(4, Count(from, RedPotion));
        count.Val1 = -1; // another day (tm_yday is never -1) starts again at 0
        Assert.Equal(MailSendResult.Success, env.Run(() => { Mail.CancelWrite(from); return SendMail(env, from, to, potion, 1, 0); }));
        Assert.Equal(1, from.Sc.Get(Mail.ScDailySendMailCnt)!.Val2);
    }

    [Fact]
    public void ExpiredMailsGoBackToTheSenderAndAreDeletedLater()
    {
        var env = new MarketEnv();
        var from = env.AddPlayer(5, 5, out var fc, zeny: 10_000);
        var to = env.AddPlayer(30, 30, out var tc);
        var potion = env.Give(from, RedPotion, 5);
        Assert.Equal(MailSendResult.Success, SendMail(env, from, to, potion, 2, 500));
        env.Map.Actor.Pump();
        var sent = env.Store.All().Single();
        env.Store.Put(new MailMessage { DestId = to.CharId, Time = sent.Time, Title = "News"u8.ToArray() }); // send_id 0: deleted, not returned
        var day = 24L * 60 * 60;

        Assert.Empty(Mail.RunExpiry(env.World, sent.Time + 15 * day - 1));
        var done = Mail.RunExpiry(env.World, sent.Time + 15 * day);
        var back = Assert.Single(done);
        Assert.Equal((sent.Id, to.CharId, from.CharId), (back.MailId, back.ReceiverId, back.NewReceiverId));
        tc.Clear();
        // the receiver tries to take the attachment before it heard: the write fails, nothing is duplicated
        Assert.NotEqual(0, env.Run(() => Mail.GetAttachment(env.World, to, sent.Id, zeny: false)));
        Assert.Equal(0, Count(to, RedPotion));
        env.Map.Actor.Pump();
        Assert.Contains(tc.Of<ZcAckDeleteMail>(), d => d.MailId == sent.Id);
        Assert.Single(tc.Of<ZcAckMailReturn>(), d => d.MailId == (uint)sent.Id && d.Fail == 0);
        Assert.DoesNotContain(MailState.Of(to).Inbox, m => m.Id == sent.Id);

        var returned = Assert.Single(MailState.Of(from).Inbox);
        Assert.Equal((Mail.InboxReturned, "RE:Hello", 500, 2), (returned.Type, Encoding.Latin1.GetString(Mail.CString(returned.Title, 50)), returned.Zeny, returned.Items.Single().Amount));
        Assert.Equal((from.CharId, to.Character.Name), (returned.DestId, returned.SendName));
        Assert.Contains(fc.Of<ZcNotifyUnreadmail>(), n => n.Result == 1);

        Assert.Equal(0, env.Run(() => Mail.GetAttachment(env.World, from, returned.Id, zeny: false)));
        Assert.Equal(5, Count(from, RedPotion)); // the attachment came back
        var gone = Assert.Single(Mail.RunExpiry(env.World, returned.Time + 15 * day));
        Assert.Equal((returned.Id, 0L), (gone.MailId, gone.NewMailId));
        Assert.Empty(env.Store.All());
    }

    [Fact]
    public void ItemsMoveBetweenCartAndStorage()
    {
        var env = new MarketEnv();
        var p = Merchant(env, 5, 5, out var client);
        var potion = env.Give(p, RedPotion, 5);
        Assert.True(env.Run(() => Cart.Put(env.World, p, potion.Index, 5)));
        env.Run(() => Cart.ToStorage(env.World, p, 2, 2)); // storage closed: nothing
        Assert.Equal(5, CartState.Of(p).Items.Single().Amount);
        Assert.Equal(0, env.Run(() => Storage.Open(p, env.Data)));
        client.Clear();
        env.Run(() => Cart.ToStorage(env.World, p, 2, 2));
        Assert.Equal(3, CartState.Of(p).Items.Single().Amount);
        Assert.Equal(2, StorageState.Of(p).Items.Single().Amount);
        Assert.Single(client.Of<ZcAddItemToStore>(), a => a.Amount == 2);
        Assert.Single(client.Of<ZcDeleteItemFromCart>(), d => d.Index == 2 && d.Amount == 2);

        env.Run(() => Cart.FromStorage(env.World, p, 1, 1));
        Assert.Equal((4, 1), (CartState.Of(p).Items.Single().Amount, StorageState.Of(p).Items.Single().Amount));

        env.FailWrites(); // a failed write moves nothing either way
        client.Clear();
        env.Run(() => Cart.ToStorage(env.World, p, 2, 1));
        env.Run(() => Cart.FromStorage(env.World, p, 1, 1));
        Assert.Equal((4, 1), (CartState.Of(p).Items.Single().Amount, StorageState.Of(p).Items.Single().Amount));
        Assert.Single(client.Of<ZcItemThrowAck>(), t => t.Index == 2 && t.Count == 0);
        Assert.Single(client.Of<ZcAckAdditemToCart>(), a => a.Result == 0);
    }

    [Fact]
    public void ChangeCartNeedsTheSkillAndTheBaseLevel()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out _);
        p.Skills[Cart.SkillPushCart] = 10;
        Assert.False(env.Run(() => Cart.Change(env.World, p, 2))); // no MC_CHANGECART
        p.Skills[Cart.SkillChangeCart] = 1;
        Assert.True(env.Run(() => Cart.Change(env.World, p, 2))); // base level 50 > 40
        Assert.False(env.Run(() => Cart.Change(env.World, p, 3))); // needs > 65
        Assert.Equal(2, CartState.Of(p).Type);
        Assert.True(env.Run(() => Cart.Change(env.World, p, 1)));
    }

    private static InventoryItem WornKnife(MarketEnv env, Player p, byte refine = 0)
    {
        var knife = env.Give(p, Knife);
        knife.Refine = refine;
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, knife.Index, (uint)EquipPos.HandR)));
        return knife;
    }

    private const int EqiHandR = EquipSlots.HandR; // equip_index EQI_HAND_R

    [Fact]
    public void RefineScriptOperationsWorkOnTheWornItem()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client);
        var knife = WornKnife(env, p);
        Assert.True(Refine.CanRefine(p, env.Data, EqiHandR));
        Assert.Equal(100, Refine.Chance(p, env.Data, EqiHandR, enriched: false)); // weapon level 1, +0 -> +1
        Assert.Equal(1, env.Run(() => Refine.Success(p, env.Data, EqiHandR)));
        Assert.NotEqual(0u, knife.Equip); // worn again
        Assert.Contains(client.Of<ZcAckItemrefining>(), a => a.Result == 0 && a.Value == 1);
        Assert.Equal(5, env.Run(() => Refine.Success(p, env.Data, EqiHandR, 4)));
        Assert.Equal(3, env.Run(() => Refine.Downgrade(p, env.Data, EqiHandR, 2)));
        Assert.Equal(-1, env.Run(() => Refine.Success(p, env.Data, 0))); // nothing worn there
        Assert.True(env.Run(() => Refine.Fail(p, env.Data, EqiHandR)));
        Assert.Equal(0, Count(p, Knife));
        Assert.Contains(client.Of<ZcAckItemrefining>(), a => a.Result == (ushort)RefineResult.Failure);
    }

    [Fact]
    public void TheRefineWindowPaysAndRefines()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(5, 5, out var client, zeny: 10_000);
        var knife = env.Give(p, Knife);
        env.Give(p, Phracon, 2);
        Assert.False(env.Run(() => Refine.Select(p, env.Data, knife.Index + 2))); // the window is not open
        env.Run(() => Refine.OpenUi(p));
        Assert.Single(client.Of<ZcOpenRefiningUi>());
        Assert.True(env.Run(() => Refine.Select(p, env.Data, knife.Index + 2)));
        var mats = client.Of<ZcRefiningMaterialList>().Single();
        var phracon = mats.Req.Single(r => r.ItemId == Phracon);
        Assert.Equal(100, (int)phracon.Chance);
        Assert.Equal(RefineResult.Success, env.Run(() => Refine.Request(env.World, p, knife.Index + 2, Phracon, false, new LowRandom())));
        Assert.Equal((1, 1, 10_000 - phracon.Zeny), ((int)knife.Refine, Count(p, Phracon), p.Character.Zeny));

        env.FailWrites();
        Assert.Null(env.Run(() => Refine.Request(env.World, p, knife.Index + 2, Phracon, false, new LowRandom())));
        // memory is back as before the attempt (the inventory holds the saved copies again)
        Assert.Equal((1, 1, 10_000 - phracon.Zeny), ((int)p.Inventory.Single(i => i.NameId == Knife).Refine, Count(p, Phracon), p.Character.Zeny));
    }

    [Fact]
    public void TheShopSearchFindsOpenShopsPagesAndClicks()
    {
        var env = new MarketEnv();
        var (seller, _, _, _) = Shop(env, 100, 0);
        var searcher = env.AddPlayer(30, 30, out var c); // far away
        Assert.Single(SearchStore.Shops(env.World), s => s.AccountId == seller.AccountId && s.Offers.Single().Amount == 6);

        // nothing happens until searchstores opened the window
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 0, 0, [RedPotion], [], 100));
        Assert.Empty(c.Sent);
        Assert.True(env.Run(() => SearchStore.Open(env.World, searcher, 2, SearchStore.EffectNormal)));
        Assert.False(env.Run(() => SearchStore.Open(env.World, searcher, 2, SearchStore.EffectNormal))); // already open
        Assert.Single(c.Of<ZcOpenSearchStoreInfo>(), o => o.Effect == 0 && o.RemainingUses == 2);

        // a price range that misses: nothing found, and the uses still go down
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 200, 300, [RedPotion], [], 100));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedNothingSearchItem);
        Assert.Equal(1, c.Of<ZcSearchStoreInfoAck>().Single().UsesCount);
        // too soon after the last search (searchstore_querydelay 10 s)
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 0, 0, [RedPotion], [], 105));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedLimitSearchTime);
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 300, 50, [RedPotion], [], 120)); // min/max swapped
        var ack = c.Of<ZcSearchStoreInfoAck>().Single();
        var hit = ack.Items.Single();
        Assert.Equal((1, 0, 0), (ack.FirstPage, ack.NextPage, ack.UsesCount));
        Assert.Equal(((uint)seller.AccountId, (uint)VendingState.Of(seller).VenderId, (uint)RedPotion, 100u, 6), (hit.Aid, hit.StoreId, hit.ItemId, hit.Price, (int)hit.Amount));
        Assert.Equal("Potions", Encoding.Latin1.GetString(hit.ShopName).TrimEnd('\0'));
        // out of uses
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 0, 0, [RedPotion], [], 200));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedSearchCnt);

        // a click shows where the shop is; a made-up click is refused
        c.Clear();
        env.Run(() => SearchStore.Click(env.World, env.Map, searcher, seller.AccountId, VendingState.Of(seller).VenderId, RedPotion));
        Assert.Single(c.Of<ZcSsilistItemClickAck>(), a => a.X == 5 && a.Y == 5);
        env.Run(() => SearchStore.Click(env.World, env.Map, searcher, seller.AccountId, 999, RedPotion));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedClickToOpenStore);
        env.Run(() => SearchStore.Close(searcher));
        Assert.False(SearchStoreState.Of(searcher).Open);

        // closing the shop withdraws it
        env.Run(() => Vending.Close(seller));
        Assert.DoesNotContain(SearchStore.Shops(env.World), s => s.AccountId == seller.AccountId);
    }

    [Fact]
    public void TheRemoteEffectOpensAFarShopAndPagesGoByTen()
    {
        var env = new MarketEnv();
        var searcher = env.AddPlayer(35, 35, out var c, zeny: 10_000);
        var sellers = new List<Player>();
        for (var i = 0; i < 12; i++)
        {
            var s = Merchant(env, 2 + i, 2, out _, zeny: 0);
            var potion = env.Give(s, RedPotion, 2);
            Assert.True(env.Run(() => Cart.Put(env.World, s, potion.Index, 2)));
            Assert.Equal(0, env.Run(() => Vending.OpenShop(env.World, s, Encoding.Latin1.GetBytes("S" + i), [(2, 2, 10 + i)], requirePrevend: false)));
            sellers.Add(s);
        }
        Assert.True(env.Run(() => SearchStore.Open(env.World, searcher, 5, SearchStore.EffectRemote, "test")));
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 0, 0, [RedPotion], [], 100));
        var first = c.Of<ZcSearchStoreInfoAck>().Single();
        Assert.Equal((1, 1, 10), (first.FirstPage, first.NextPage, first.Items.Count));
        c.Clear();
        env.Run(() => SearchStore.Next(env.World, searcher));
        var second = c.Of<ZcSearchStoreInfoAck>().Single();
        Assert.Equal((0, 0, 2), (second.FirstPage, second.NextPage, second.Items.Count));
        c.Clear();
        env.Run(() => SearchStore.Next(env.World, searcher)); // nothing more
        Assert.Empty(c.Sent);

        // the remote click opens the far shop, and buying from it skips the range check
        var far = sellers[11];
        env.Run(() => SearchStore.Click(env.World, env.Map, searcher, far.AccountId, VendingState.Of(far).VenderId, RedPotion));
        Assert.Single(c.Of<ZcPcPurchaseItemlistFrommc>(), l => l.Aid == (uint)far.AccountId);
        Assert.Equal(VendResult.Success, env.Run(() => Vending.Purchase(env.World, env.Map, searcher, far.Id, VendingState.Of(far).VenderId, [(1, 2)])));
        Assert.Equal(1, Count(searcher, RedPotion));
        Assert.Single(SearchStore.Shops(env.World), s => s.AccountId == far.AccountId && s.Offers.Single().Amount == 1); // republished after the sale
    }

    [Fact]
    public void BuyingStoresAreSearchedToo()
    {
        var env = new MarketEnv();
        var buyer = env.AddPlayer(5, 5, out _, zeny: 1000);
        env.Give(buyer, Jellopy, 1);
        Assert.Equal(0, env.Run(() => BuyingStore.Create(env.World, buyer, 500, true, "Buying"u8.ToArray(), [(Jellopy, 3, 10)], requireSetup: false)));
        var searcher = env.AddPlayer(6, 5, out var c);
        Assert.True(env.Run(() => SearchStore.Open(env.World, searcher, 1, SearchStore.EffectNormal)));
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeBuyingStore, 0, 0, [Jellopy], [], 100));
        var hit = c.Of<ZcSearchStoreInfoAck>().Single().Items.Single();
        Assert.Equal(((uint)BuyingStoreState.Of(buyer).BuyerId, (uint)Jellopy, 10u, 3), (hit.StoreId, hit.ItemId, hit.Price, (int)hit.Amount));
        // a vending search does not see buying stores, and an unknown item id fails the search
        Assert.True(env.Run(() => { SearchStore.Close(searcher); return SearchStore.Open(env.World, searcher, 2, SearchStore.EffectNormal); }));
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeVending, 0, 0, [Jellopy], [], 300));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedNothingSearchItem);
        c.Clear();
        env.Run(() => SearchStore.Query(env.World, searcher, SearchStore.TypeBuyingStore, 0, 0, [99_999_999], [], 400));
        Assert.Single(c.Of<ZcSearchStoreInfoFailed>(), f => f.Reason == SearchStore.FailedNothingSearchItem);
    }
}
