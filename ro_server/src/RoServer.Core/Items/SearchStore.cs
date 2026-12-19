// The shop search window (Universal Catalog): searchstores opens it, the player searches every open vending
// or buying store for item ids (and cards), pages through the results, and clicks one to see where the shop is
// (effect 0) or to open it remotely (effect 1).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/searchstore.cpp:63-361 (open, query, querynext, next, clear, close, click, queryremote, clearremote)
//  - src/map/vending.cpp vending_search / vending_searchall, src/map/buyingstore.cpp buyingstore_search /
//    buyingstore_searchall (the per-shop matching)
//  - src/map/clif.cpp:19490-19620 clif_open_search_store_info, clif_search_store_info_ack / _failed / _click_ack
//    and the clif_parse_SearchStoreInfo* handlers
//
// rathena walks the vending and buying store databases of the one map server thread. Here every shop owner lives
// on its own map queue, so each shop publishes a copy of what it offers (Publish, called by Vending and
// BuyingStore on its own queue whenever the shop opens, sells/buys or closes) and the search reads those copies.
// A click still checks the copy, which is as fresh as the owner's last change.
//
// Left out: a remotely opened shop on ANOTHER map (effect 1) is refused with SSI_FAILED_SSILIST_CLICK_TO_OPEN_STORE,
// because buying from it would touch two map queues at once; on the same map the remote open bypasses the range
// checks as in rathena. Item options in the results are empty, as rathena's made-up item has none.
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>One item a shop offers (s_search_store_info_item without the shop part).</summary>
public sealed record StoreOffer(int NameId, int Amount, int Price, int[] Cards, byte Refine, byte Grade);

/// <summary>A published copy of an open vending (Type 0) or buying store (Type 1).</summary>
public sealed record StoreSnapshot(int Type, int AccountId, int StoreId, byte[] Title, string Map, int X, int Y, IReadOnlyList<StoreOffer> Offers);

/// <summary>sd->searchstore.</summary>
public sealed class SearchStoreState
{
    private static readonly ConditionalWeakTable<Player, SearchStoreState> States = new();
    public static SearchStoreState Of(Player p) => States.GetValue(p, _ => new SearchStoreState());

    public List<(StoreSnapshot Shop, StoreOffer Offer)> Items { get; } = [];
    /// <summary>Pages already sent to the client.</summary>
    public int Pages { get; set; }
    public int Uses { get; set; }
    public int RemoteId { get; set; }
    /// <summary>Unix seconds before which no new query is allowed.</summary>
    public long NextQueryTime { get; set; }
    public int Effect { get; set; }
    public int Type { get; set; }
    /// <summary>Only shops on this map (null: everywhere).</summary>
    public string? Map { get; set; }
    public bool Open { get; set; }
}

public static class SearchStore
{
    public const int ResultsPerPage = 10;                    // SEARCHSTORE_RESULTS_PER_PAGE
    public const int TypeVending = 0, TypeBuyingStore = 1;   // e_searchstore_searchtype
    public const int EffectNormal = 0, EffectRemote = 1;     // e_searchstore_effecttype
    // e_searchstore_failure
    public const byte FailedNothingSearchItem = 0, FailedOverMaxCount = 1, FailedSearchCnt = 2, FailedLimitSearchTime = 3,
        FailedClickToOpenStore = 4;

    private static readonly ConditionalWeakTable<GameWorld, ConcurrentDictionary<(int Type, int AccountId), StoreSnapshot>> Boards = new();

    private static ConcurrentDictionary<(int Type, int AccountId), StoreSnapshot> Board(GameWorld world) =>
        Boards.GetValue(world, _ => new());

    /// <summary>The shops the search sees (tests, the Game API).</summary>
    public static IReadOnlyCollection<StoreSnapshot> Shops(GameWorld world) => Board(world).Values.ToList();

    /// <summary>Publishes (or withdraws) the player's vending and buying store. Runs on the player's map queue.</summary>
    public static void Publish(Player p)
    {
        if ((p.Map ?? p.PendingMap)?.World is not { } world)
        { // already off the map: withdraw everywhere
            foreach (var (_, all) in Boards)
            {
                all.TryRemove((TypeVending, p.AccountId), out _);
                all.TryRemove((TypeBuyingStore, p.AccountId), out _);
            }
            return;
        }
        var board = Board(world);
        var mapName = (p.Map ?? p.PendingMap)!.Name;
        var v = VendingState.Of(p);
        if (v.Open)
        {
            var cart = CartState.Of(p);
            var offers = v.Entries.Select(e => cart.Items.FirstOrDefault(i => i.Index == e.CartIndex) is { } it
                    ? new StoreOffer(it.NameId, e.Amount, e.Price, it.Cards.ToArray(), it.Refine, it.EnchantGrade) : null)
                .OfType<StoreOffer>().ToList();
            board[(TypeVending, p.AccountId)] = new StoreSnapshot(TypeVending, p.AccountId, v.VenderId, v.Title, mapName, p.X, p.Y, offers);
        }
        else board.TryRemove((TypeVending, p.AccountId), out _);
        var b = BuyingStoreState.Of(p);
        if (b.Open)
        {
            var offers = b.Items.Where(i => i.Amount > 0).Select(i => new StoreOffer(i.ItemId, i.Amount, i.Price, new int[4], 0, 0)).ToList();
            board[(TypeBuyingStore, p.AccountId)] = new StoreSnapshot(TypeBuyingStore, p.AccountId, b.BuyerId, b.Title, mapName, p.X, p.Y, offers);
        }
        else board.TryRemove((TypeBuyingStore, p.AccountId), out _);
    }

    /// <summary>searchstore_open: false when the window is already open. map limits the search to one map.</summary>
    public static bool Open(GameWorld world, Player p, int uses, int effect, string? map = null)
    {
        var st = SearchStoreState.Of(p);
        if (st.Open) return false;
        st.Open = true;
        st.Uses = uses;
        st.Effect = effect;
        st.Map = map;
        // clif_open_search_store_info
        if (world.Data.Battle.Get("feature.search_stores", 1) != 0)
            p.Send(new ZcOpenSearchStoreInfo { Effect = (ushort)effect, RemainingUses = (byte)Math.Min(uses, byte.MaxValue) });
        return true;
    }

    /// <summary>searchstore_query (clif_parse_SearchStoreInfo).</summary>
    public static void Query(GameWorld world, Player sd, int type, uint minPrice, uint maxPrice, IReadOnlyList<int> itemList, IReadOnlyList<int> cardList, long nowSeconds)
    {
        var st = SearchStoreState.Of(sd);
        var data = world.Data;
        if (!st.Open) return;
        if (type is not (TypeVending or TypeBuyingStore)) return; // Unknown search type
        if (st.NextQueryTime > nowSeconds)
        {
            Failed(world, sd, FailedLimitSearchTime);
            return;
        }
        if (st.Uses == 0)
        {
            Failed(world, sd, FailedSearchCnt);
            return;
        }
        // uses counter must be updated before validating the next search
        st.Uses--;
        st.Type = type;
        st.NextQueryTime = nowSeconds + data.Battle.Get("searchstore_querydelay", 10);
        // drop previous results
        Clear(sd);
        // validate lists
        if (itemList.Any(id => data.Items.Get(id) is null) || cardList.Any(id => data.Items.Get(id) is null))
        {
            Failed(world, sd, FailedNothingSearchItem);
            Ack(world, sd); // update uses
            return;
        }
        if (maxPrice < minPrice) (minPrice, maxPrice) = (maxPrice, minPrice);
        var maxResults = data.Battle.Get("searchstore_maxresults", 30);
        foreach (var shop in Board(world).Values.Where(s => s.Type == type).OrderBy(s => s.StoreId))
        {
            if (shop.AccountId == sd.AccountId) continue; // skip own shop, if any
            if (st.Map is not null && !string.Equals(shop.Map, st.Map, StringComparison.OrdinalIgnoreCase)) continue;
            if (!SearchAll(data, st, shop, type, minPrice, maxPrice, itemList, cardList, maxResults))
            { // exceeded result size
                Failed(world, sd, FailedOverMaxCount);
                break;
            }
        }
        if (st.Items.Count > 0)
        {
            Ack(world, sd); // present results
            st.Pages++;     // one page displayed
        }
        else
        {
            Clear(sd);
            Failed(world, sd, FailedNothingSearchItem); // notify of failure (must go before updating uses)
            Ack(world, sd);                             // update uses
        }
    }

    /// <summary>vending_searchall / buyingstore_searchall for one shop; false when the result set is full.</summary>
    private static bool SearchAll(GameData data, SearchStoreState st, StoreSnapshot shop, int type, uint minPrice, uint maxPrice,
        IReadOnlyList<int> itemList, IReadOnlyList<int> cardList, int maxResults)
    {
        foreach (var wanted in itemList)
        {
            var offer = shop.Offers.FirstOrDefault(o => o.NameId == wanted && (type == TypeVending || o.Amount > 0));
            if (offer is null) continue; // not found
            if (minPrice != 0 && minPrice > (uint)offer.Price) continue; // too low price
            if (maxPrice != 0 && maxPrice < (uint)offer.Price) continue; // too high price
            if (cardList.Count > 0 && type == TypeVending)
            { // check cards (buying stores ignore them, as there cannot be any)
                if (IsSpecial(offer.Cards[0])) continue; // something, that is not a carded
                var slots = data.Items.Get(offer.NameId)?.Slots ?? 0;
                var c = 0;
                for (; c < slots && c < 4 && offer.Cards[c] != 0; c++)
                    if (cardList.Contains(offer.Cards[c])) break; // found
                if (c == slots || c >= 4 || offer.Cards[c] == 0) continue; // no card match
            }
            if (st.Items.Count >= maxResults) return false; // Check if the result set is full
            st.Items.Add((shop, offer));
        }
        return true;
    }

    /// <summary>itemdb_isspecial: forged, created or pet eggs (CARD0_FORGE 0x00FF, CARD0_CREATE 0x00FE, CARD0_PET 0x0100).</summary>
    private static bool IsSpecial(int card0) => card0 is 0x00FF or 0x00FE or 0x0100;

    /// <summary>searchstore_querynext: more results than the pages sent.</summary>
    public static bool QueryNext(SearchStoreState st) => st.Items.Count > 0 && (st.Items.Count - 1) / ResultsPerPage > st.Pages;

    /// <summary>searchstore_next (clif_parse_SearchStoreInfoNextPage).</summary>
    public static void Next(GameWorld world, Player sd)
    {
        var st = SearchStoreState.Of(sd);
        if (!st.Open || st.Items.Count <= st.Pages * ResultsPerPage) return; // nothing (more) to display
        Ack(world, sd);
        st.Pages++;
    }

    /// <summary>searchstore_clear.</summary>
    public static void Clear(Player sd)
    {
        var st = SearchStoreState.Of(sd);
        st.RemoteId = 0; // searchstore_clearremote
        st.Items.Clear();
        st.Pages = 0;
    }

    /// <summary>searchstore_close (clif_parse_CloseSearchStoreInfo, and when the player leaves).</summary>
    public static void Close(Player sd)
    {
        var st = SearchStoreState.Of(sd);
        if (!st.Open) return;
        Clear(sd);
        st.Uses = 0;
        st.Open = false;
    }

    /// <summary>searchstore_queryremote: sd opened account_id's shop remotely (range checks are skipped).</summary>
    public static bool QueryRemote(Player sd, int accountId)
    {
        var st = SearchStoreState.Of(sd);
        return st.Open && st.Items.Count > 0 && st.RemoteId == accountId;
    }

    /// <summary>searchstore_click (clif_parse_SearchStoreInfoListItemClick).</summary>
    public static void Click(GameWorld world, MapInstance map, Player sd, int accountId, int storeId, int nameId)
    {
        var st = SearchStoreState.Of(sd);
        if (!st.Open || st.Items.Count == 0) return;
        st.RemoteId = 0; // searchstore_clearremote
        if (!st.Items.Any(i => i.Shop.StoreId == storeId && i.Shop.AccountId == accountId && i.Offer.NameId == nameId))
        { // no such result, crafted
            Failed(world, sd, FailedClickToOpenStore);
            return;
        }
        // no longer online, no longer vending/buying or not the same shop, or item no longer sold/bought
        if (world.OnlineByAccount(accountId) is null || !Board(world).TryGetValue((st.Type, accountId), out var shop)
            || shop.StoreId != storeId || !shop.Offers.Any(o => o.NameId == nameId && (st.Type == TypeVending || o.Amount > 0)))
        {
            Failed(world, sd, FailedClickToOpenStore);
            return;
        }
        var sameMap = string.Equals(shop.Map, map.Name, StringComparison.OrdinalIgnoreCase);
        switch (st.Effect)
        {
            case EffectNormal: // display coords; not on same map, wipe previous marker
                sd.Send(sameMap ? new ZcSsilistItemClickAck { X = (short)shop.X, Y = (short)shop.Y } : new ZcSsilistItemClickAck { X = -1, Y = -1 });
                break;
            case EffectRemote: // open remotely, to bypass range checks
                if (!sameMap)
                {
                    Failed(world, sd, FailedClickToOpenStore); // another map queue: not ported (see the file header)
                    return;
                }
                st.RemoteId = accountId;
                if (st.Type == TypeVending) Vending.ListRequest(map, sd, accountId);
                else BuyingStore.OpenList(world, map, sd, accountId);
                break;
        }
    }

    /// <summary>clif_search_store_info_failed.</summary>
    private static void Failed(GameWorld world, Player sd, byte reason)
    {
        if (world.Data.Battle.Get("feature.search_stores", 1) == 0) return;
        sd.Send(new ZcSearchStoreInfoFailed { Reason = reason });
    }

    /// <summary>clif_search_store_info_ack: the current page.</summary>
    private static void Ack(GameWorld world, Player sd)
    {
        if (world.Data.Battle.Get("feature.search_stores", 1) == 0) return;
        var st = SearchStoreState.Of(sd);
        var start = st.Pages * ResultsPerPage;
        var end = Math.Min(st.Items.Count, start + ResultsPerPage);
        var items = new List<ZcSearchStoreInfoAckSub>();
        for (var i = start; i < end; i++)
        {
            var (shop, o) = st.Items[i];
            var d = world.Data.Items.Get(o.NameId);
            items.Add(new ZcSearchStoreInfoAckSub
            {
                StoreId = (uint)shop.StoreId, Aid = (uint)shop.AccountId, ShopName = Mail.CString(shop.Title, Vending.MessageSize - 1),
                ItemId = (uint)o.NameId, ItemType = (byte)(d?.ClientType ?? 0), Price = (uint)o.Price, Amount = (ushort)o.Amount,
                Slot = new Equipslotinfo { Card0 = (uint)o.Cards[0], Card1 = (uint)o.Cards[1], Card2 = (uint)o.Cards[2], Card3 = (uint)o.Cards[3] },
                OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(), Refine = o.Refine, Grade = o.Grade,
            });
        }
        sd.Send(new ZcSearchStoreInfoAck
        {
            FirstPage = (byte)(st.Pages == 0 ? 1 : 0), NextPage = (byte)(QueryNext(st) ? 1 : 0),
            UsesCount = (byte)Math.Min(st.Uses, byte.MaxValue), Items = items,
        });
    }
}
