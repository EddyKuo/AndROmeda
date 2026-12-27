// NPC shops: the buy/sell choice, the two lists and the two deals.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:2386-2420 npc_buysellsel
//  - src/map/npc.cpp:2795-2928 npc_buylist (NPCTYPE_SHOP and NPCTYPE_MARKETSHOP stock; no script shops)
//  - src/map/npc.cpp:3030-3118 npc_selllist (NPCTYPE_SHOP; no script shops)
//  - src/map/clif.cpp:2235-2262 clif_buylist, 2265-2311 clif_selllist,
//    12259-12330 clif_parse_NpcBuySellSelected / clif_parse_NpcBuyListSend,
//    12333-12360 clif_npc_sell_result / clif_parse_NpcSellListSend
//  - src/map/pc.cpp:1261-1316 pc_can_sell_item (NPCTYPE_SHOP), 5689-5719 pc_modifybuyvalue /
//    pc_modifysellvalue, 5729-5770 pc_checkadditem, 5772-5785 pc_inventoryblank
//
// Differences on purpose:
// - Buying and selling write zeny and items in one database transaction before the result packet
//   (Items/EconomyCommit.cs); if the write fails nothing changed and the client gets "failed".
// - The sell list is checked as a whole before anything is deleted (the same index twice is
//   counted together), so a bad list changes nothing; rathena deletes as it goes.
// - Item stack limits are checked in pc_checkadditem (Stack.Inventory). item_avail view ids, the shop_exp bonus and logging are not ported.
// - pc_equippoint_sub sends item_db Locations for equipment (no dual-wield dagger rule).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>e_purchase_result (src/map/clif.hpp:182).</summary>
public enum PurchaseResult : byte { Succeed = 0, FailMoney = 1, FailWeight = 2, FailCount = 3 }

public static class NpcShop
{
    private const int McDiscount = 37, McOvercharge = 38, RgCompulsion = 224; // skill_db ids

    /// <summary>clif_parse_NpcBuySellSelected + npc_buysellsel: type 0 buy, 1 sell.</summary>
    public static bool SelectDealType(MapInstance map, Player p, int npcId, int type)
    {
        var nd = map.FindNpc(npcId);
        if (nd is null || !NpcClick.CheckNear(p, nd)) return false;
        if (nd.Subtype != NpcSubtype.Shop || nd.Spawn.ShopType != NpcShopType.Shop) return false; // "no such shop npc"
        if (nd.HiddenFor(p)) return false; // npc_is_hidden_dynamicnpc (npc.cpp:2404-2406)
        var st = NpcPlayerState.Of(p);
        st.ShopId = npcId;
        if (type == 0) p.Send(BuyList(p, nd, map.Data!));
        else p.Send(SellList(p, map.Data!));
        return true;
    }

    /// <summary>clif_buylist.</summary>
    public static ZcPcPurchaseItemlist BuyList(Player p, Npc nd, GameData data)
    {
        var packet = new ZcPcPurchaseItemlist();
        foreach (var it in nd.Shop)
        {
            var d = data.Items.Get(it.ItemId);
            if (d is null) continue;
            packet.Items.Add(new ZcPcPurchaseItemlistSub
            {
                Price = (uint)it.Price,
                DiscountPrice = (uint)(nd.Spawn.Discount ? ModifyBuyValue(p, it.Price, data.Battle) : it.Price),
                ItemType = (byte)d.ClientType,
                ItemId = (uint)it.ItemId,
                ViewSprite = (ushort)d.View,
                Location = d.IsEquip ? (uint)d.Locations : 0,
            });
        }
        return packet;
    }

    /// <summary>clif_selllist: every stack the player may sell, with its sell price and overcharge price.</summary>
    public static ZcPcSellItemlist SellList(Player p, GameData data)
    {
        var packet = new ZcPcSellItemlist();
        foreach (var it in p.Inventory.OrderBy(i => i.Index))
        {
            if (it.NameId <= 0 || data.Items.Get(it.NameId) is not { } d) continue;
            if (!CanSell(p, it, data)) continue;
            int price;
            if (data.Battle.Get("rental_item_novalue", 0) != 0 && it.ExpireTime is not null) price = 0;
            else
            {
                price = d.Sell;
                if (price < 0) continue;
            }
            packet.Items.Add(new ZcPcSellItemlistSub { Index = (ushort)(it.Index + 2), Price = (uint)price, Overcharge = (uint)ModifySellValue(p, price, data.Battle) });
        }
        return packet;
    }

    /// <summary>clif_parse_NpcBuyListSend: npc_buylist, then the shop is closed and the result sent.</summary>
    public static PurchaseResult HandleBuy(MapInstance map, Player p, IReadOnlyList<(int ItemId, int Amount)> items)
    {
        var st = NpcPlayerState.Of(p);
        var result = PurchaseResult.FailMoney;
        if (st.ShopId != 0)
        {
            // zeny and items are written in one transaction before the client hears of it (EconomyCommit.cs, PRD §5.8)
            var ok = EconomyCommit.Run(map.World?.Economy, [p], () => (result = Buy(map, p, items)) == PurchaseResult.Succeed);
            if (!ok && result == PurchaseResult.Succeed) result = PurchaseResult.FailCount; // the database write failed: nothing changed
        }
        st.ShopId = 0; // Clear shop data.
        p.Send(new ZcPcPurchaseResult { Result = (byte)result });
        return result;
    }

    /// <summary>clif_parse_NpcSellListSend: npc_selllist; 0 done, 1 failed.</summary>
    public static int HandleSell(MapInstance map, Player p, IReadOnlyList<(int Index, int Amount)> items)
    {
        var st = NpcPlayerState.Of(p);
        var fail = 1;
        if (st.ShopId != 0)
        {
            var ok = EconomyCommit.Run(map.World?.Economy, [p], () => (fail = Sell(map, p, items)) == 0);
            if (!ok) fail = 1; // a failed list or a failed database write: nothing changed
        }
        st.ShopId = 0; // Clear shop data.
        p.Send(new ZcPcSellResult { Result = (byte)fail });
        return fail;
    }

    /// <summary>npc_buylist for NPCTYPE_SHOP.</summary>
    public static PurchaseResult Buy(MapInstance map, Player p, IReadOnlyList<(int ItemId, int Amount)> items) => Buy(map, p, items, out _);

    /// <summary>
    /// npc_buylist for NPCTYPE_SHOP and NPCTYPE_MARKETSHOP (a limited stock is checked and lowered; the caller writes
    /// it to table market); bought is each line with its amount after the nonstackable rule.
    /// </summary>
    public static PurchaseResult Buy(MapInstance map, Player p, IReadOnlyList<(int ItemId, int Amount)> items, out IReadOnlyList<(int ItemId, int Amount)> bought)
    {
        bought = [];
        var data = map.Data!;
        var shopId = NpcPlayerState.Of(p).ShopId;
        var nd = map.FindNpc(shopId) ?? map.World?.Npcs.Get(shopId); // a floating shop (callshop) has no map
        if (nd is null || !NpcClick.CheckNear(p, nd)) return PurchaseResult.FailCount;
        if (nd.Subtype != NpcSubtype.Shop || nd.Spawn.ShopType is not (NpcShopType.Shop or NpcShopType.MarketShop)) return PurchaseResult.FailCount;
        if (items.Count == 0) return PurchaseResult.FailCount;
        var market = nd.Spawn.ShopType == NpcShopType.MarketShop;
        var marketIndex = new List<int>(items.Count);
        var marketTaken = new Dictionary<int, long>(); // shop entry -> quantity of every line so far

        double z = 0;
        long w = 0;
        var newSlots = 0;
        var buy = new List<(ItemData Item, int Amount)>(items.Count);
        // process entries in buy list, one by one
        foreach (var (itemId, qty) in items)
        {
            // find this entry in the shop's sell list
            var j = -1;
            for (var k = 0; k < nd.Shop.Count; k++) if (nd.Shop[k].ItemId == itemId) { j = k; break; }
            if (j < 0) return PurchaseResult.FailCount; // no such item in shop
            var shop = nd.Shop[j];
            // rathena compares each line with the stock (npc.cpp:2835-2840) and checks again while giving (2898-2905),
            // after the zeny is paid and earlier lines are given; the lines of one item are added up here so the stock
            // is known to be enough before anything changes (刻意不同)
            var taken = marketTaken.GetValueOrDefault(j) + qty;
            if (market && shop.Qty >= 0 && taken > shop.Qty) return PurchaseResult.FailCount;
            marketTaken[j] = taken;
            marketIndex.Add(j);
            var amount = (ushort)qty; // uint16 amount
            if (data.Items.Get(shop.ItemId) is not { } d) return PurchaseResult.FailCount; // item no longer in itemdb
            if (!InventoryOps.IsStackable(d) && amount > 1) amount = 1; // you can't buy more than 1 of equipment types

            switch (CheckAddItem(p, d, amount))
            {
                case AddCheck.Exist: break;
                case AddCheck.New: newSlots += InventoryOps.IsStackable(d) ? 1 : amount; break;
                case AddCheck.OverAmount: return PurchaseResult.FailWeight;
            }
            var value = shop.Price;
            if (nd.Spawn.Discount) value = ModifyBuyValue(p, value, data.Battle);
            z += (double)value * amount;
            w += (long)d.Weight * amount;
            buy.Add((d, amount));
        }

        if (z > p.Character.Zeny) return PurchaseResult.FailMoney; // Not enough Zeny
        if (w + p.Status.Weight > p.Status.MaxWeight) return PurchaseResult.FailWeight; // Too heavy
        if (InventoryBlank(p) < newSlots) return PurchaseResult.FailCount; // Not enough space to store items

        Experience.PayZeny(p, (int)z);
        for (var i = 0; i < buy.Count; i++)
        {
            var (d, amount) = buy[i];
            if (market && nd.Shop[marketIndex[i]] is { Qty: >= 0 } stock)
            {
                if (amount > stock.Qty) return PurchaseResult.FailCount;
                nd.SetShopEntry(marketIndex[i], stock with { Qty = stock.Qty - amount });
            }
            var getAmount = InventoryOps.IsStackable(d) ? amount : 1;
            for (var k = 0; k < amount; k += getAmount)
                InventoryOps.Add(p, data, new InventoryItem { NameId = d.Id, Identify = true }, getAmount);
        }
        bought = buy.ConvertAll(b => (b.Item.Id, b.Amount));
        return PurchaseResult.Succeed;
    }

    /// <summary>npc_selllist for NPCTYPE_SHOP: 0 done, 1 failed (nothing changed).</summary>
    public static int Sell(MapInstance map, Player p, IReadOnlyList<(int Index, int Amount)> items)
    {
        var data = map.Data!;
        var shopId = NpcPlayerState.Of(p).ShopId;
        var nd = map.FindNpc(shopId) ?? map.World?.Npcs.Get(shopId); // a floating shop (callshop) has no map
        if (nd is null || !NpcClick.CheckNear(p, nd) || nd.Subtype != NpcSubtype.Shop || nd.Spawn.ShopType != NpcShopType.Shop) return 1;

        double z = 0;
        var take = new Dictionary<int, int>();
        // verify the sell list
        foreach (var (index, amount) in items)
        {
            var idx = index - 2;
            if (idx >= InventoryOps.MaxInventory || idx < 0 || amount < 0) return 1;
            var it = p.Inventory.FirstOrDefault(i => i.Index == idx);
            if (it is null || it.NameId == 0 || data.Items.Get(it.NameId) is not { } d) return 1;
            var total = take.GetValueOrDefault(idx) + amount;
            if (it.Amount < total) return 1;
            if (!CanSell(p, it, data)) return 1; // In official server, this illegal attempt the player will be disconnected
            var value = data.Battle.Get("rental_item_novalue", 0) != 0 && it.ExpireTime is not null ? 0 : ModifySellValue(p, d.Sell, data.Battle);
            z += (double)value * amount;
            take[idx] = total;
        }

        // delete items
        foreach (var (idx, amount) in take)
            if (amount > 0 && !InventoryOps.Delete(p, data, idx, amount, reason: 6)) return 1;

        if (z > int.MaxValue) z = int.MaxValue; // MAX_ZENY
        Experience.GetZeny(p, (int)z);
        return 0;
    }

    internal enum AddCheck { Exist, New, OverAmount }

    /// <summary>pc_checkadditem (pc.cpp:5729-5763, with the item_db Stack.Inventory limit).</summary>
    internal static AddCheck CheckAddItem(Player p, ItemData d, int amount)
    {
        if (amount > InventoryOps.MaxAmount) return AddCheck.OverAmount;
        if (!InventoryOps.IsStackable(d)) return AddCheck.New;
        if (InventoryOps.OverStack(d.StackInventory, d, amount)) return AddCheck.OverAmount; // pc.cpp:5744-5745
        foreach (var it in p.Inventory.OrderBy(i => i.Index))
        {
            if (it.NameId != d.Id) continue;
            if (amount > InventoryOps.MaxAmount - it.Amount || InventoryOps.OverStack(d.StackInventory, d, amount, it.Amount)) return AddCheck.OverAmount; // pc.cpp:5753
            // If the item is in the inventory already, but the player is not allowed to use that many slots anymore
            if (it.Index >= p.Character.InventorySlots) return AddCheck.OverAmount;
            return AddCheck.Exist;
        }
        return AddCheck.New;
    }

    /// <summary>pc_inventoryblank: free slots below inventory_slots.</summary>
    internal static int InventoryBlank(Player p) =>
        p.Character.InventorySlots - p.Inventory.Count(i => i.NameId != 0 && i.Index < p.Character.InventorySlots);

    /// <summary>pc_can_sell_item for NPCTYPE_SHOP (pc.cpp:1261-1314).</summary>
    public static bool CanSell(Player p, InventoryItem it, GameData data)
    {
        var battle = data.Battle;
        if (!p.CanGiveItems(data.Groups)) return false;
        if (it.Equip > 0 || it.Amount < 0) return false;
        if (battle.Get("hide_fav_sell", 0) != 0 && it.Favorite) return false; // Cannot sell favs (optional config)
        if (battle.Get("rental_transaction", 1) == 0 && it.ExpireTime is not null) return false; // Cannot Sell Rental Items
        if (it.EquipSwitch != 0) return false;
        if (it.Cards[0] == 0x0100 && it.Attribute == 1) return false; // itemdb_ishatched_egg
        // NPCTYPE_SHOP: a bound item is sellable with allow_bound_sell & ISR_BOUND_SELLABLE (0x1), a guild-bound one
        // only by the guild master when ISR_BOUND_GUILDLEADER_ONLY (0x4) is set
        var allowBound = battle.Get("allow_bound_sell", 0);
        if (it.Bound != 0 && (allowBound & 0x1) != 0
            && (it.Bound != 2 || (allowBound & 0x4) == 0 || IsGuildMaster(p)))
            return true;
        if (!ItemViews.Allowed(it, data.Items, ItemTrade.NoSell, data.Groups.Level(p.GroupId))) return false;
        if (it.Bound != 0 && !p.CanGiveBoundedItems(data.Groups)) return false; // Don't allow sale of bound items
        return true;
    }

    /// <summary>sd->guild && sd->status.char_id == sd->guild->guild.member[0].char_id.</summary>
    private static bool IsGuildMaster(Player p) =>
        p.Character.GuildId is > 0 && p.Map?.World?.Guilds.Find(p.Character.GuildId.Value) is { } g && g.Members[0].CharId == p.CharId;

    /// <summary>pc_modifybuyvalue: MC_DISCOUNT or RG_COMPULSION, at least min_shop_buy.</summary>
    public static int ModifyBuyValue(Player p, int orig, BattleConfig battle)
    {
        int val = orig, rate1 = 0, rate2 = 0;
        if (p.Skills.GetValueOrDefault(McDiscount) is var s1 and > 0) rate1 = 5 + s1 * 2 - (s1 == 10 ? 1 : 0); // merchant discount
        if (p.Skills.GetValueOrDefault(RgCompulsion) is var s2 and > 0) rate2 = 5 + s2 * 4; // rogue discount
        if (rate1 < rate2) rate1 = rate2;
        if (rate1 != 0) val = (int)(orig * (double)(100 - rate1) / 100.0);
        return Math.Max(val, battle.Get("min_shop_buy", 1));
    }

    /// <summary>pc_modifysellvalue: MC_OVERCHARGE, at least min_shop_sell.</summary>
    public static int ModifySellValue(Player p, int orig, BattleConfig battle)
    {
        int val = orig, rate = 0;
        if (p.Skills.GetValueOrDefault(McOvercharge) is var s and > 0) rate = 5 + s * 2 - (s == 10 ? 1 : 0); // OverCharge
        if (rate != 0) val = (int)(orig * (double)(100 + rate) / 100.0);
        return Math.Max(val, battle.Get("min_shop_sell", 0));
    }
}
