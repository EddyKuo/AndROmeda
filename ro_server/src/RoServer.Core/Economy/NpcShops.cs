// Marketshop and cashshop NPCs: opening the window, buying, closing.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:2244-2267 npc_click (NPCTYPE_CASHSHOP / MARKETSHOP), 2426-2445 npc_cashshop_process_payment
//    (NPCTYPE_CASHSHOP), 2515-2604 npc_cashshop_buylist, 2613-2630 npc_shop_currency_type (NPCTYPE_CASHSHOP),
//    2795-2928 npc_buylist (the NPCTYPE_MARKETSHOP stock parts, in Items/NpcShop.cs Buy)
//  - src/map/clif.cpp:2329-2370 clif_npc_market_open, 2376-2380 clif_parse_NPCMarketClosed,
//    2385-2422 clif_npc_market_purchase_ack, 2426-2457 clif_parse_NPCMarketPurchase, 17411-17441 clif_cashshop_show,
//    17459-17481 clif_cashshop_ack, 17507-17543 clif_parse_npccashshop_buy
//
// Differences on purpose:
// - Points, zeny and items are written in one database transaction before the result packet (EconomyWrite /
//   EconomyCommit); a failed write changes nothing and the client gets a failure (ERROR_TYPE_SYSTEM / result failed).
// - The market stock is written to table market (NpcMarket.ToSql) only after that transaction succeeded, and a
//   floating marketshop's stock is changed under a lock on the NPC (players on different map actors buy at once).
// - itemshop and pointshop NPCs are not placed (none in rathena's npc tree), so only their shared paths are here.
// - Script-controlled shops (master_nd, npcshopattach) and pet eggs (pet_create_egg) are not ported.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Economy;

/// <summary>e_CASHSHOP_ACK (src/map/npc.hpp).</summary>
public enum CashShopAck : ushort { None = 0, Npc = 1, System = 2, InventoryWeight = 3, Exchange = 4, ItemId = 5, Money = 6, Amount = 7, PurchaseFail = 8 }

public static class NpcShops
{
    private const int ColorRed = 0xFF0000; // color_table[COLOR_RED] as RGB (MessagePacket swaps it)

    /// <summary>The shop the player has open (sd->npc_shopid): on its map, or a floating one opened by callshop.</summary>
    public static Npc? ShopOf(MapInstance map, Player p)
    {
        var id = NpcPlayerState.Of(p).ShopId;
        return id == 0 ? null : map.FindNpc(id) ?? map.World?.Npcs.Get(id);
    }

    /// <summary>npc_click / callshop on an NPCTYPE_MARKETSHOP: false (message 534) when nothing is in stock.</summary>
    public static bool OpenMarket(MapInstance map, Player p, Npc nd)
    {
        if (!nd.Shop.Any(i => i.Qty != 0))
        {
            var msg = map.Data?.Msg(534) ?? "Shop is out of stock! Please come back later.";
            p.Send(ScriptUnits.MessagePacket(p, System.Text.Encoding.Latin1.GetBytes(msg), true, ColorRed));
            return false;
        }
        NpcPlayerState.Of(p).ShopId = nd.Id;
        if (map.Data is { } data) MarketOpen(p, nd, data);
        return true;
    }

    /// <summary>clif_npc_market_open: nothing while trading; opening sets sd->state.trading.</summary>
    public static void MarketOpen(Player p, Npc nd, GameData data)
    {
        var trade = TradeState.Of(p);
        if (trade.Trading) return;
        var packet = new ZcNpcMarketOpen();
        foreach (var it in nd.Shop)
        {
            if (it.ItemId == 0 || data.Items.Get(it.ItemId) is not { } id) continue;
            packet.Items.Add(new ZcNpcMarketOpenSub
            {
                ItemId = (uint)it.ItemId,
                ItemType = (byte)id.ClientType,
                Price = (uint)it.Price,
                Qty = (uint)it.Qty,
                Weight = (ushort)id.Weight,
                Location = id.IsEquip ? (uint)id.Locations : 0, // pc_equippoint_sub
            });
        }
        p.Send(packet);
        trade.Trading = true;
    }

    /// <summary>clif_parse_NPCMarketClosed.</summary>
    public static void MarketClosed(Player p)
    {
        NpcPlayerState.Of(p).ShopId = 0;
        TradeState.Of(p).Trading = false;
    }

    /// <summary>
    /// pc_close_npc's npc_shopid = 0 (pc.cpp:9746): no shop window counts as open any more. The marketshop's trading flag
    /// and the barter flags go with it; rathena leaves those until the client closes the window or the player warps, and a
    /// player raised where they died could not click an NPC meanwhile (code review R8-4b, deliberate difference). On the
    /// player's map actor.
    /// </summary>
    public static void CloseWindows(MapInstance? map, Player p)
    {
        if (map is not null && ShopOf(map, p) is { Subtype: NpcSubtype.Shop, Spawn.ShopType: NpcShopType.MarketShop }) MarketClosed(p);
        NpcPlayerState.Of(p).ShopId = 0;
        NpcBarter.WindowsClosed(p);
    }

    /// <summary>clif_parse_NPCMarketPurchase: npc_buylist, then clif_npc_market_purchase_ack.</summary>
    public static PurchaseResult MarketPurchase(MapInstance map, Player p, IReadOnlyList<(int ItemId, int Amount)> items)
    {
        if (NpcPlayerState.Of(p).ShopId == 0) return PurchaseResult.FailCount;
        var result = PurchaseResult.FailCount;
        IReadOnlyList<(int ItemId, int Amount)> bought = [];
        // the stock check and the stock change happen under one lock: a floating marketshop is shared by every map
        var nd = ShopOf(map, p);
        lock ((object?)nd ?? p)
        {
            var before = nd?.Shop;
            var ok = EconomyCommit.Run(map.World?.Economy, [p], () =>
                (result = NpcShop.Buy(map, p, items, out bought)) == PurchaseResult.Succeed);
            if (!ok && result == PurchaseResult.Succeed) result = PurchaseResult.FailCount; // the database write failed
            if (nd is not null && before is not null)
            {
                if (result != PurchaseResult.Succeed) nd.SetShop(before); // nothing was sold
                else if (nd.Spawn.ShopType == NpcShopType.MarketShop && map.World is { } w)
                    foreach (var it in nd.Shop)
                        if (it.Qty >= 0 && before.FirstOrDefault(b => b.ItemId == it.ItemId) is { } old && old.Qty != it.Qty)
                            NpcMarket.ToSql(w, nd, it); // npc_market_tosql
            }
        }
        // clif_npc_market_purchase_ack: nothing when the shop is gone
        if (ShopOf(map, p) is { } shop)
        {
            var ack = new ZcNpcMarketPurchaseResult { Result = (ushort)(result == PurchaseResult.Succeed ? 0 : 0xFFFF) };
            if (result == PurchaseResult.Succeed)
                foreach (var (itemId, amount) in bought)
                    if (shop.Shop.FirstOrDefault(s => s.ItemId == itemId) is { } s)
                        ack.Items.Add(new ZcNpcMarketPurchaseResultSub { ItemId = (uint)itemId, Qty = (ushort)amount, Price = (uint)s.Price });
            p.Send(ack);
        }
        return result;
    }

    /// <summary>npc_shop_currency_type for NPCTYPE_CASHSHOP: cash and Kafra points.</summary>
    private static (int Cash, int Kafra) Currency(GameWorld? world, Player p) =>
        world is null ? (0, 0) : (AccountPoints.Of(world, p).Cash, AccountPoints.Of(world, p).Kafra);

    /// <summary>clif_cashshop_show.</summary>
    public static void ShowCashShop(GameWorld? world, Player p, Npc nd)
    {
        NpcPlayerState.Of(p).ShopId = nd.Id;
        var (cash, kafra) = Currency(world, p);
        var packet = new ZcPcCashPointItemlist { CashPoints = (uint)cash, KafraPoints = (uint)kafra };
        foreach (var it in nd.Shop)
        {
            if (world?.Data.Items.Get(it.ItemId) is not { } id) continue; // itemdb_search would give the dummy item
            packet.Items.Add(new ZcPcCashPointItemlistSub
            {
                Price = (uint)it.Price, DiscountPrice = (uint)it.Price, ItemType = (byte)id.ClientType, ItemId = (uint)it.ItemId,
            });
        }
        p.Send(packet);
    }

    /// <summary>clif_parse_npccashshop_buy: npc_cashshop_buylist, then clif_cashshop_ack.</summary>
    public static CashShopAck CashShopBuy(MapInstance map, Player p, int kafraPoints, IReadOnlyList<(int ItemId, int Amount)> items)
    {
        var res = TradeState.Of(p).Trading || NpcPlayerState.Of(p).ShopId == 0 ? CashShopAck.Npc : BuyList(map, p, kafraPoints, items);
        var (cash, kafra) = Currency(map.World, p);
        p.Send(new ZcPcCashPointUpdate { CashPoints = (uint)cash, KafraPoints = (uint)kafra, Error = (ushort)res });
        return res;
    }

    /// <summary>npc_cashshop_buylist for NPCTYPE_CASHSHOP.</summary>
    public static CashShopAck BuyList(MapInstance map, Player p, int points, IReadOnlyList<(int ItemId, int Amount)> items)
    {
        var nd = ShopOf(map, p);
        if (nd is null || nd.Subtype != NpcSubtype.Shop || nd.Spawn.ShopType is NpcShopType.Shop or NpcShopType.MarketShop)
            return CashShopAck.Npc;
        if (TradeState.Of(p).Trading) return CashShopAck.Exchange;
        if (map.World is not { } world) return CashShopAck.System;
        var data = world.Data;

        var newSlots = 0;
        long w = 0, vt = 0;
        var buy = new List<(ItemData Item, int Amount)>(items.Count);
        // Validating Process
        foreach (var (itemId, qty) in items)
        {
            var amount = qty;
            if (data.Items.Get(itemId) is not { } id || amount <= 0) return CashShopAck.ItemId;
            var shop = nd.Shop.FirstOrDefault(s => s.ItemId == itemId);
            if (shop is null || shop.Price <= 0) return CashShopAck.ItemId;
            if (!InventoryOps.IsStackable(id) && amount > 1) amount = 1; // a hexed packet: nonstackable items one at a time
            switch (NpcShop.CheckAddItem(p, id, amount))
            {
                case NpcShop.AddCheck.New: newSlots += InventoryOps.IsStackable(id) ? 1 : amount; break;
                case NpcShop.AddCheck.OverAmount: return CashShopAck.InventoryWeight;
            }
            vt += (long)shop.Price * amount;
            w += (long)id.Weight * amount;
            buy.Add((id, amount));
        }
        if (w + p.Status.Weight > p.Status.MaxWeight) return CashShopAck.InventoryWeight;
        if (NpcShop.InventoryBlank(p) < newSlots) return CashShopAck.InventoryWeight;
        var price = (int)Math.Min(vt, int.MaxValue);
        if (points > price) points = price;

        var res = CashShopAck.None;
        var ok = EconomyWrite.Run(world, p, () =>
        {
            // npc_cashshop_process_payment (NPCTYPE_CASHSHOP)
            var (cash, kafra) = Currency(world, p);
            if (kafra < points || cash < price - points || !CashShop.PayCash(world, p, price, points))
            {
                res = CashShopAck.Money;
                return false;
            }
            // Delivery Process
            foreach (var (id, amount) in buy)
            {
                var getAmount = InventoryOps.IsStackable(id) ? amount : 1;
                for (var j = 0; j < amount; j += getAmount)
                    InventoryOps.Add(p, data, new InventoryItem { NameId = id.Id, Identify = true }, getAmount);
            }
            return true;
        });
        if (!ok && res == CashShopAck.None) res = CashShopAck.System; // the database write failed: nothing changed
        return res;
    }
}
