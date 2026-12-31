// Buying stores. Ported from rathena src/map/buyingstore.cpp:36-508 (buyingstore_setup,
// buyingstore_create, buyingstore_close, buyingstore_open, buyingstore_trade) and
// src/map/clif.cpp:19148-19440 (clif_buyingstore_open, clif_parse_ReqOpenBuyingStore,
// clif_buyingstore_open_failed, clif_buyingstore_myitemlist, clif_buyingstore_entry,
// clif_parse_ReqCloseBuyingStore, clif_buyingstore_disappear_entry, clif_parse_ReqClickBuyingStore,
// clif_buyingstore_itemlist, clif_parse_ReqTradeBuyingStore, clif_buyingstore_trade_failed_buyer,
// clif_buyingstore_update_item, clif_buyingstore_delete_item, clif_buyingstore_trade_failed_seller)
// (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - A sale writes seller and buyer (zeny and inventory) in one transaction before either client
//   hears of it (Market.Run); rathena saves both afterwards (save_settings & CHARSAVE_VENDING).
// - The buyingstores / buyingstore_items tables (autotrade persistence) are written with the owner's save, like the
//   vendings rows (Items/Autotrade.cs, Host Persistence/AutotradeStore.cs).
// SC_NOCHAT with MANNER_NOROOM: buyingstore_setup and buyingstore_create return 2 with no reply (buyingstore.cpp:76-79,
// 143-146, feat46).
// Left out: search store, pc_can_give_items GM checks, cell nobuyingstore, bound item permissions, logging.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>One wanted item (rathena s_buyingstore_item).</summary>
public sealed record BuyingStoreItem(int ItemId, int Amount, int Price);

/// <summary>rathena sd->state.buyingstore, buyer_id, buyingstore (slots, zenylimit, items) and message.</summary>
public sealed class BuyingStoreState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, BuyingStoreState> States = new();

    public static BuyingStoreState Of(Player p) => States.GetValue(p, _ => new BuyingStoreState());

    public bool Open { get; set; }
    public int BuyerId { get; set; }
    /// <summary>Slots granted by buyingstore_setup; while the store is open the number of items.</summary>
    public int Slots { get; set; }
    public int ZenyLimit { get; set; }
    public byte[] Title { get; set; } = [];
    public List<BuyingStoreItem> Items { get; } = [];
}

public static class BuyingStore
{
    public const int MaxSlots = 5;           // MAX_BUYINGSTORE_SLOTS
    public const int MaxPrice = 99990000;    // BUYINGSTORE_MAX_PRICE
    public const int MaxAmount = 9999;       // BUYINGSTORE_MAX_AMOUNT

    // e_buyingstore_failure
    public const int FailCreate = 1, FailCreateOverweight = 2, FailBuyerZeny = 3, FailBuyerNoItems = 4,
        FailSellerFailed = 5, FailSellerCount = 6, FailSellerZeny = 7;

    private static int _nextId;

    /// <summary>New stores get ids above id: the highest of the stored ones, whose rows are kept (Autotrade.cs).</summary>
    public static void IdsAfter(int id)
    {
        int now;
        while ((now = Volatile.Read(ref _nextId)) < id) Interlocked.CompareExchange(ref _nextId, id, now);
    }

    /// <summary>
    /// buyingstore_setup (ALL_BUYING_STORE): the client opens the buying store window with slots entries. 0 on success, 1
    /// when the player cannot open one now.
    /// </summary>
    public static int Setup(GameWorld world, Player p, int slots)
    {
        if (world.Data.Battle.Get("feature.buying_store", 1) == 0 || VendingState.Of(p).Open || BuyingStoreState.Of(p).Open
            || TradeState.Of(p).PartnerId != 0 || slots == 0)
            return 1;
        if (Manner.Blocks(p, Manner.NoRoom)) return 2; // custom: mute limitation (buyingstore.cpp:76-79)
        // Ported from rathena src/map/buyingstore.cpp:81-85 buyingstore_setup (commit 1c33058), GPL-3.0
        if (Market.MapFlag(world, p, MapFlags.NoBuyingStore))
        {
            Cart.Display(p, Market.NoShopHere); // msg 276
            return 3;
        }
        slots = Math.Min(slots, MaxSlots);
        BuyingStoreState.Of(p).Slots = slots;
        p.Send(new ZcOpenBuyingStore { Count = (byte)slots });
        return 0;
    }

    /// <summary>clif_buyingstore_entry for one viewer.</summary>
    public static ZcBuyingStoreEntry Board(Player p) => new() { MakerAid = (uint)p.AccountId, StoreName = BuyingStoreState.Of(p).Title };

    /// <summary>
    /// buyingstore_create. Returns 0 on success, 1 cannot open, 5 invalid count or result, 7 overweight. requireSetup false
    /// is the GM / API path that opens without the skill window (slots = MAX_BUYINGSTORE_SLOTS).
    /// </summary>
    public static int Create(GameWorld world, Player p, int zenyLimit, bool result, byte[] storeName, IReadOnlyList<(int ItemId, int Amount, int Price)> items, bool requireSetup = true)
    {
        var st = BuyingStoreState.Of(p);
        var data = world.Data;
        if (!result || items.Count == 0) return 5; // canceled, or no items
        // Ported from rathena src/map/buyingstore.cpp:148-152 buyingstore_create (commit 1c33058), GPL-3.0
        // (clif_parse_ReqOpenBuyingStore checks the same flag first, clif.cpp:19174)
        if (Market.MapFlag(world, p, MapFlags.NoBuyingStore))
        {
            Cart.Display(p, Market.NoShopHere); // msg 276
            return 3;
        }
        if (!requireSetup && st.Slots == 0 && !st.Open && !VendingState.Of(p).Open) st.Slots = MaxSlots;
        if (data.Battle.Get("feature.buying_store", 1) == 0 || TradeState.Of(p).PartnerId != 0 || st.Open || st.Slots == 0
            || items.Count > st.Slots || zenyLimit <= 0 || zenyLimit > p.Character.Zeny || storeName.Length == 0 || storeName[0] == 0)
        { // disabled or invalid input
            st.Slots = 0;
            p.Send(new ZcFailedOpenBuyingStoreToBuyer { Result = FailCreate, Weight = 0 });
            return 1;
        }
        if (Manner.Blocks(p, Manner.NoRoom)) return 2; // custom: mute limitation (buyingstore.cpp:143-146)
        var weight = unchecked((uint)p.Status.Weight); // uint32 weight = sd->weight (buyingstore.cpp:117, 160)
        var list = new List<BuyingStoreItem>();
        // check item list
        foreach (var (itemId, amount, price) in items)
        {
            var id = data.Items.Get(itemId);
            // invalid input
            if (id is null || amount == 0) break;
            // invalid price: unlike vending, items cannot be bought at 0 Zeny
            if (price <= 0 || price > MaxPrice) break;
            // restrictions: allowed and no character-bound items
            if (!id.BuyingStore || ((id.Trade & ItemTrade.NoTrade) != 0 && p.GroupId < id.TradeOverride)) break;
            var owned = p.Inventory.FirstOrDefault(i => i.NameId == itemId && i.Amount > 0);
            // At least one must be owned
            if (owned is null) break;
            // too many items of same kind
            if (owned.Amount + amount > MaxAmount) break;
            // duplicate check. as the client does this too, only malicious intent should be caught here
            if (list.Any(l => l.ItemId == itemId)) break;
            weight = unchecked(weight + (uint)id.Weight * (uint)amount); // buyingstore.cpp:205
            list.Add(new BuyingStoreItem(itemId, amount, price));
        }
        if (list.Count != items.Count)
        { // invalid item/amount/price
            st.Slots = 0;
            p.Send(new ZcFailedOpenBuyingStoreToBuyer { Result = FailCreate, Weight = 0 });
            return 5;
        }
        // pc_getpercentweight(sd, weight) >= major_overweight_rate: not able to carry all wanted items (90%) (buyingstore.cpp:218)
        if (WeightStatus.Percent(p, weight) >= data.Battle.Get("major_overweight_rate", 90))
        {
            st.Slots = 0;
            p.Send(new ZcFailedOpenBuyingStoreToBuyer { Result = FailCreateOverweight, Weight = weight });
            return 7;
        }
        // success
        st.Open = true;
        st.BuyerId = Interlocked.Increment(ref _nextId);
        st.ZenyLimit = zenyLimit;
        st.Slots = list.Count; // store actual amount of items
        st.Items.Clear();
        st.Items.AddRange(list);
        st.Title = storeName.Length > Vending.MessageSize - 1 ? storeName[..(Vending.MessageSize - 1)] : storeName;
        p.Send(MyItemList(p, data));
        SearchStore.Publish(p);
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, Board(p), p); // clif_buyingstore_entry: AREA_WOS
        return 0;
    }

    /// <summary>clif_buyingstore_myitemlist.</summary>
    public static ZcMyitemlistBuyingStore MyItemList(Player p, GameData data)
    {
        var st = BuyingStoreState.Of(p);
        return new ZcMyitemlistBuyingStore
        {
            Aid = (uint)p.Id, ZenyLimit = (uint)st.ZenyLimit,
            Items = st.Items.Select(i => Sub(i, data)).ToList(),
        };
    }

    private static ZcBuyingStoreItemSub Sub(BuyingStoreItem i, GameData data) => new()
    {
        Price = (uint)i.Price, Amount = (ushort)i.Amount, ItemType = (byte)(data.Items.Get(i.ItemId)?.ClientType ?? ItemType.Etc), ItemId = (uint)i.ItemId,
    };

    /// <summary>buyingstore_close.</summary>
    public static void Close(Player p)
    {
        var st = BuyingStoreState.Of(p);
        if (!st.Open)
        {
            st.Slots = 0;
            return;
        }
        st.Open = false;
        st.BuyerId = 0;
        st.Slots = 0;
        st.ZenyLimit = 0;
        st.Items.Clear();
        SearchStore.Publish(p);
        // notify other players
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, new ZcDisappearBuyingStoreEntry { MakerAid = (uint)p.AccountId }, p);
    }

    /// <summary>buyingstore_open: sends the list of the buyer with account id aid.</summary>
    public static bool OpenList(GameWorld world, MapInstance map, Player sd, int aid)
    {
        if (world.Data.Battle.Get("feature.buying_store", 1) == 0 || TradeState.Of(sd).PartnerId != 0) return false; // not allowed to sell
        if (map.Find(aid) is not Player pl || !BuyingStoreState.Of(pl).Open) return false; // not online or not buying
        if (!SearchStore.QueryRemote(sd, aid) && !MapInstance.InArea(sd.X, sd.Y, pl.X, pl.Y)) return false; // out of view range
        var st = BuyingStoreState.Of(pl);
        // success
        sd.Send(new ZcAckItemlistBuyingStore
        {
            Aid = (uint)pl.Id, StoreId = (uint)st.BuyerId, ZenyLimit = (uint)st.ZenyLimit,
            Items = st.Items.Select(i => Sub(i, world.Data)).ToList(),
        });
        return true;
    }

    private static void SellerFailed(Player sd, int result, int itemId) =>
        sd.Send(new ZcFailedTradeBuyingStoreToSeller { Result = (ushort)result, ItemId = (uint)itemId });

    /// <summary>
    /// buyingstore_trade: sd sells (client inventory index, item id, amount) entries to the buying store of account aid
    /// with store id buyerId. Returns 0 when sold, otherwise the e_buyingstore_failure the seller was told (0 also for an
    /// empty list).
    /// </summary>
    public static int Trade(GameWorld world, MapInstance map, Player sd, int aid, int buyerId, IReadOnlyList<(int Index, int ItemId, int Amount)> items)
    {
        var data = world.Data;
        if (items.Count == 0) return 0; // nothing to do
        if (data.Battle.Get("feature.buying_store", 1) == 0 || TradeState.Of(sd).PartnerId != 0)
        { // not allowed to sell
            SellerFailed(sd, FailSellerFailed, 0);
            return FailSellerFailed;
        }
        if (map.Find(aid) is not Player pl || !BuyingStoreState.Of(pl).Open || BuyingStoreState.Of(pl).BuyerId != buyerId)
        { // not online, not buying or not same store
            SellerFailed(sd, FailSellerFailed, 0);
            return FailSellerFailed;
        }
        if (!SearchStore.QueryRemote(sd, aid) && !MapInstance.InArea(sd.X, sd.Y, pl.X, pl.Y))
        { // out of view range
            SellerFailed(sd, FailSellerFailed, 0);
            return FailSellerFailed;
        }
        var st = BuyingStoreState.Of(pl);
        // buyer lost zeny in the mean time? fix the limit
        if (pl.Character.Zeny < st.ZenyLimit) st.ZenyLimit = pl.Character.Zeny;

        long weight = pl.Status.Weight;
        long zeny = 0;
        // check item list
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            // duplicate check. as the client does this too, only malicious intent should be caught here
            for (var k = 0; k < i; k++)
                if (items[k].Index == item.Index)
                {
                    SellerFailed(sd, FailSellerFailed, item.ItemId);
                    return FailSellerFailed;
                }
            var index = item.Index - 2;
            var it = sd.Inventory.FirstOrDefault(x => x.Index == index);
            // invalid input
            if (index is < 0 or >= InventoryOps.MaxInventory || it is null || data.Items.Get(it.NameId) is not { } d
                || it.NameId != item.ItemId || it.Amount < item.Amount)
            {
                SellerFailed(sd, FailSellerFailed, item.ItemId);
                return FailSellerFailed;
            }
            // non-tradable item
            if (it.ExpireTime is not null || !ItemViews.Allowed(it, data.Items, ItemTrade.NoTrade, Math.Max(sd.GroupId, pl.GroupId))
                || it.Cards.Any(c => c != 0))
            {
                SellerFailed(sd, FailSellerFailed, item.ItemId);
                return FailSellerFailed;
            }
            var listIdx = st.Items.FindIndex(x => x.ItemId == item.ItemId);
            // there is no such item or the buyer has already bought all of them
            if (listIdx < 0 || st.Items[listIdx].Amount == 0)
            {
                SellerFailed(sd, FailSellerFailed, item.ItemId);
                return FailSellerFailed;
            }
            // buyer does not need that much of the item
            if (st.Items[listIdx].Amount < item.Amount)
            {
                SellerFailed(sd, FailSellerCount, item.ItemId);
                return FailSellerCount;
            }
            // buyer does not have enough space for this item
            if (ItemViews.CheckAdd(pl, d, item.Amount) == ItemViews.AddCheck.OverAmount)
            {
                SellerFailed(sd, FailSellerFailed, item.ItemId);
                return FailSellerFailed;
            }
            // normally this is not supposed to happen, as the total weight is checked upon creation, but the buyer could have gained items
            if ((long)item.Amount * d.Weight > pl.Status.MaxWeight - weight)
            {
                SellerFailed(sd, FailSellerFailed, item.ItemId);
                return FailSellerFailed;
            }
            weight += (long)item.Amount * d.Weight;
            // buyer does not have enough zeny
            if ((long)item.Amount * st.Items[listIdx].Price > st.ZenyLimit - zeny)
            {
                SellerFailed(sd, FailSellerZeny, item.ItemId);
                return FailSellerZeny;
            }
            zeny += (long)item.Amount * st.Items[listIdx].Price;
        }

        var savedItems = st.Items.ToList();
        var savedLimit = st.ZenyLimit;
        var ok = Market.Run(world, [sd, pl], new MarketWrites(), () =>
        {
            // process item list
            foreach (var item in items)
            {
                var listIdx = st.Items.FindIndex(x => x.ItemId == item.ItemId);
                var price = st.Items[listIdx].Price;
                var z = item.Amount * price;
                var index = item.Index - 2;
                var it = sd.Inventory.First(x => x.Index == index);
                // move item
                if (InventoryOps.Add(pl, data, it, item.Amount) != AddItemResult.Success)
                    throw new InvalidOperationException("buying store: the checked item did not fit"); // rolled back by Market.Run
                InventoryOps.Delete(sd, data, index, item.Amount, notify: false); // pc_delitem flag 1: ZC_ITEM_DELETE_BUYING_STORE instead
                st.Items[listIdx] = st.Items[listIdx] with { Amount = st.Items[listIdx].Amount - item.Amount };
                // pay up
                Status.Experience.PayZeny(pl, z);
                Status.Experience.GetZeny(sd, z);
                st.ZenyLimit -= z;
                // notify clients
                sd.Send(new ZcItemDeleteBuyingStore { Index = (ushort)(index + 2), Amount = (ushort)item.Amount, Price = (uint)price });
                pl.Send(new ZcUpdateItemFromBuyingStore2
                {
                    ItemId = (uint)item.ItemId, Amount = (ushort)item.Amount, Zeny = (uint)pl.Character.Zeny, ZenyLimit = (uint)st.ZenyLimit,
                    CharId = (uint)sd.CharId, UpdateTime = (uint)WallClock.Of(sd).UnixSeconds(),
                });
            }
            return true;
        });
        if (!ok)
        {
            st.Items.Clear();
            st.Items.AddRange(savedItems);
            st.ZenyLimit = savedLimit;
            SellerFailed(sd, FailSellerFailed, items[0].ItemId);
            return FailSellerFailed;
        }
        SearchStore.Publish(pl);
        // check whether or not there is still something to buy
        if (st.Items.All(i => i.Amount == 0))
            pl.Send(new ZcFailedTradeBuyingStoreToBuyer { Result = FailBuyerNoItems }); // everything was bought
        else if (st.ZenyLimit == 0)
            pl.Send(new ZcFailedTradeBuyingStoreToBuyer { Result = FailBuyerZeny }); // zeny limit reached
        else
            return 0; // continue buying
        // cannot continue buying
        Close(pl);
        if (Autotrade.IsOn(pl)) Autotrade.Quit(pl); // remove auto-trader (buyingstore.cpp:501-504)
        return 0;
    }
}
