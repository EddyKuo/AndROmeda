// The cash shop and its points. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/cashshop.cpp:28-139 CashShopDatabase::parseBodyNode, findItemInTab
//  - src/map/cashshop.cpp:441-627 cashshop_buylist
//  - src/map/cashshop.hpp:27-56 e_cash_shop_tab, e_cashshop_result
//  - src/map/pc.cpp pc_paycash, pc_getcash (cashshop_show_points is "no" by default: no chat lines)
//  - src/map/clif.cpp:17249-17400 clif_cashshop_open, clif_cashshop_list (the request handlers are in RoServer.Host)
// The purchase (points taken, items given) is one database write (EconomyWrite); results go out only after it.
// Left out: the sales tab (sales table, sale_* timers; a purchase from CASHSHOP_TAB_SALE is refused as not on
// sale), pet eggs (pet_create_egg: an egg is given as a plain item), cash logging (log_cash), the
// ENABLE_CASHSHOP_PREVIEW_PATCH fields, the item's own stack limit (pc_checkadditem's item_db stack check).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Economy;

/// <summary>e_cash_shop_tab (cashshop.hpp:27-38).</summary>
public enum CashShopTab : ushort { New = 0, Hot, Limited, Rental, Permanent, Scrolls, Consumables, Other, Sale, Max }

/// <summary>e_cashshop_result (cashshop.hpp:42-56).</summary>
public static class CashShopResult
{
    public const int Success = 0, ErrorSystem = 1, ShortageCash = 2, UnknownItem = 3, InventoryWeight = 4, InventoryItemCount = 5,
        PcState = 6, OverProductTotalCount = 7, SomeBuyFailure = 8, RuneOverCount = 9, EachItemOverCount = 10, Unknown = 11, Busy = 12;
}

public sealed record CashItem(int ItemId, int Price);

/// <summary>db/item_cash.yml (and db/import/item_cash.yml).</summary>
public sealed class CashShopDb
{
    private readonly SortedDictionary<CashShopTab, List<CashItem>> _tabs = [];

    public static CashShopDb Empty => new();

    public IEnumerable<(CashShopTab Tab, IReadOnlyList<CashItem> Items)> Tabs => _tabs.Select(t => (t.Key, (IReadOnlyList<CashItem>)t.Value));

    public CashItem? Find(CashShopTab tab, int itemId) =>
        _tabs.TryGetValue(tab, out var items) ? items.FirstOrDefault(i => i.ItemId == itemId) : null;

    /// <summary>Adds or replaces an item of a tab (what a later Body entry does).</summary>
    public void Put(CashShopTab tab, int itemId, int price)
    {
        if (!_tabs.TryGetValue(tab, out var items)) _tabs[tab] = items = [];
        var i = items.FindIndex(c => c.ItemId == itemId);
        if (i >= 0) items[i] = new CashItem(itemId, price);
        else items.Add(new CashItem(itemId, price));
    }

    public static CashShopDb Load(RathenaPaths paths, ItemDb items, Action<string>? warn = null)
    {
        var db = new CashShopDb();
        foreach (var node in RathenaYaml.Bodies(paths, "db/item_cash.yml", "ITEM_CASH_DB"))
        {
            if (RathenaYaml.Str(node, "Tab") is not { } name) continue;
            if (!Enum.TryParse<CashShopTab>(name, ignoreCase: true, out var tab) || tab >= CashShopTab.Max || !Enum.IsDefined(tab))
            {
                warn?.Invoke($"Invalid tab CASHSHOP_TAB_{name}, skipping.");
                continue;
            }
            if (!db._tabs.ContainsKey(tab) && !RathenaYaml.Has(node, "Items")) continue;
            if (!node.Children.TryGetValue(new YamlDotNet.RepresentationModel.YamlScalarNode("Items"), out var list)
                || list is not YamlDotNet.RepresentationModel.YamlSequenceNode seq) continue;
            if (!db._tabs.ContainsKey(tab)) db._tabs[tab] = [];
            foreach (var it in seq.Children.OfType<YamlDotNet.RepresentationModel.YamlMappingNode>())
            {
                if (RathenaYaml.Str(it, "Item") is not { } itemName) break;
                if (items.Get(itemName) is not { } item)
                {
                    warn?.Invoke($"Cash item {itemName} does not exist, skipping.");
                    continue;
                }
                if (!long.TryParse(RathenaYaml.Str(it, "Price"), out var price)) break;
                if (price <= 0 || price > AccountPoints.MaxCash)
                {
                    warn?.Invoke($"Price of {itemName} has to be between 1 and MAX_CASHPOINT.");
                    break;
                }
                db.Put(tab, item.Id, (int)price);
            }
        }
        return db;
    }
}

/// <summary>Per player cash shop state (sd->state.cashshop_open, sd->status.cashshop_sent).</summary>
public sealed class CashShopState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, CashShopState> States = new();
    public static CashShopState Of(Player p) => States.GetValue(p, _ => new CashShopState());
    public bool Open { get; set; }
    public bool ListSent { get; set; }
}

public static class CashShop
{
    /// <summary>MF_NOCASHSHOP of e_mapflag (map.hpp).</summary>
    public const int MapFlagNoCashShop = 70;

    /// <summary>clif_cashshop_open.</summary>
    public static ZcSeCashshopOpen Open(GameWorld world, Player sd, int tab)
    {
        var pts = AccountPoints.Of(world, sd);
        return new ZcSeCashshopOpen { CashPoints = (uint)pts.Cash, KafraPoints = (uint)pts.Kafra, Tab = (uint)tab };
    }

    /// <summary>clif_cashshop_list: one packet per tab that has items (sales tab included: PACKETVER_SUPPORTS_SALES).</summary>
    public static IEnumerable<ZcAckSchedulerCashitem> List(CashShopDb db)
    {
        const int itemSize = 8, header = 8;
        foreach (var (tab, items) in db.Tabs)
        {
            if (items.Count == 0) continue; // the client only expects filled tabs
            var p = new ZcAckSchedulerCashitem { TabNum = (short)tab };
            foreach (var item in items)
            {
                p.Items.Add(new CashshopListItem { ItemId = (uint)item.ItemId, Price = (uint)item.Price });
                if (header + (p.Items.Count + 1) * itemSize >= short.MaxValue)
                {
                    p.Count = (short)p.Items.Count;
                    yield return p;
                    p = new ZcAckSchedulerCashitem { TabNum = (short)tab };
                }
            }
            p.Count = (short)p.Items.Count;
            yield return p;
        }
    }

    /// <summary>clif_cashshop_result.</summary>
    public static ZcSePcBuyCashitemResult Result(GameWorld world, Player sd, int itemId, int result)
    {
        var pts = AccountPoints.Of(world, sd);
        return new ZcSePcBuyCashitemResult { ItemId = (uint)itemId, Result = (ushort)result, CashPoints = (uint)pts.Cash, KafraPoints = (uint)pts.Kafra };
    }

    /// <summary>
    /// pc_paycash (pc.cpp:5866-5901): price is paid with "points" Kafra points and the rest (price - points) in cash points;
    /// false (nothing taken) when either is short. As in rathena, Kafra points above the price make the cash part
    /// negative, which adds the difference to the cash points (kept within 0..MAX_CASHPOINT here instead of overflowing).
    /// </summary>
    public static bool PayCash(GameWorld world, Player sd, int price, int points)
    {
        var pts = AccountPoints.Of(world, sd);
        points = Math.Clamp(points, 0, AccountPoints.MaxKafra); // prevent command UB
        var cash = (long)price - points;
        if (pts.Cash < cash || pts.Kafra < points) return false;
        if (cash != 0) pts.Cash = (int)Math.Clamp(pts.Cash - cash, 0, AccountPoints.MaxCash);
        if (points != 0) pts.Kafra -= points;
        return true;
    }

    /// <summary>pc_getcash: adds cash (or, when cash is 0, Kafra points) up to the maximum; returns what was added.</summary>
    public static int GetCash(GameWorld world, Player sd, int cash, int points)
    {
        var pts = AccountPoints.Of(world, sd);
        cash = Math.Clamp(cash, 0, AccountPoints.MaxCash);
        points = Math.Clamp(points, 0, AccountPoints.MaxKafra);
        if (cash > 0)
        {
            if (cash > AccountPoints.MaxCash - pts.Cash) cash = AccountPoints.MaxCash - pts.Cash;
            pts.Cash += cash;
            return cash;
        }
        if (points > 0)
        {
            if (points > AccountPoints.MaxKafra - pts.Kafra) points = AccountPoints.MaxKafra - pts.Kafra;
            pts.Kafra += points;
            return points;
        }
        return -1;
    }

    private enum AddCheck { Exist, New, OverAmount }

    /// <summary>pc_checkadditem (pc.cpp:5729-5763, with the item_db Stack.Inventory limit).</summary>
    private static AddCheck CheckAddItem(Player p, ItemData d, int amount)
    {
        if (amount > InventoryOps.MaxAmount) return AddCheck.OverAmount;
        if (!InventoryOps.IsStackable(d)) return AddCheck.New;
        if (InventoryOps.OverStack(d.StackInventory, d, amount)) return AddCheck.OverAmount; // pc.cpp:5744-5745
        foreach (var it in p.Inventory.OrderBy(i => i.Index))
        {
            if (it.NameId != d.Id) continue;
            if (amount > InventoryOps.MaxAmount - it.Amount || InventoryOps.OverStack(d.StackInventory, d, amount, it.Amount)) return AddCheck.OverAmount; // pc.cpp:5753
            if (it.Index >= p.Character.InventorySlots) return AddCheck.OverAmount;
            return AddCheck.Exist;
        }
        return AddCheck.New;
    }

    private static int InventoryBlank(Player p) =>
        p.Character.InventorySlots - p.Inventory.Count(i => i.NameId != 0 && i.Index < p.Character.InventorySlots);

    /// <summary>
    /// cashshop_buylist: checks every line, takes the points, gives the items, all in one database write. The client gets
    /// ZC_SE_PC_BUY_CASHITEM_RESULT per item given on success, one error result otherwise. Returns the result code.
    /// </summary>
    public static int BuyList(GameWorld world, CashShopDb db, Player sd, int kafraPoints, IReadOnlyList<(int ItemId, int Amount, int Tab)> list)
    {
        if (TradeState.Of(sd).Trading) return Fail(world, sd, 0, CashShopResult.PcState);
        long totalCash = 0, totalWeight = 0;
        var newSlots = 0;
        var listed = new Dictionary<int, int>(); // item -> quantity of every line so far
        foreach (var (nameid, quantity, tab) in list)
        {
            if (tab < 0 || tab >= (int)CashShopTab.Max) return Fail(world, sd, nameid, CashShopResult.Unknown);
            if (db.Find((CashShopTab)tab, nameid) is not { } cashItem) return Fail(world, sd, nameid, CashShopResult.UnknownItem);
            if (world.Data.Items.Get(nameid) is not { } id) return Fail(world, sd, nameid, CashShopResult.UnknownItem);
            // the client blocks buying more than 99 of one item at a time: a higher quantity is a forged packet
            if ((uint)quantity > 99) return Fail(world, sd, nameid, CashShopResult.Unknown);
            if (tab == (int)CashShopTab.Sale) return Fail(world, sd, nameid, CashShopResult.Unknown); // no sales (left out)
            switch (CheckAddItem(sd, id, quantity))
            {
                case AddCheck.New: newSlots += InventoryOps.IsStackable(id) ? 1 : quantity; break;
                case AddCheck.OverAmount: return Fail(world, sd, nameid, CashShopResult.OverProductTotalCount);
            }
            // rathena checks each line alone and finds a stack overflow only while giving, with the points taken
            // (cashshop.cpp:510, 535, 585); the lines of one item are added up here so it is refused before paying
            var sum = listed.GetValueOrDefault(nameid) + quantity;
            listed[nameid] = sum;
            if (sum > quantity && InventoryOps.IsStackable(id) && CheckAddItem(sd, id, sum) == AddCheck.OverAmount)
                return Fail(world, sd, nameid, CashShopResult.OverProductTotalCount);
            totalCash += (long)cashItem.Price * quantity;
            totalWeight += (long)id.Weight * quantity;
        }
        if (totalWeight + sd.Status.Weight > sd.Status.MaxWeight) return Fail(world, sd, 0, CashShopResult.InventoryWeight);
        if (InventoryBlank(sd) < newSlots) return Fail(world, sd, 0, CashShopResult.InventoryItemCount);
        if (totalCash > uint.MaxValue) return Fail(world, sd, 0, CashShopResult.ShortageCash); // uint32 totalcash would wrap

        var result = CashShopResult.Success;
        var ok = EconomyWrite.Run(world, sd, () =>
        {
            if (!PayCash(world, sd, (int)Math.Min(totalCash, int.MaxValue), kafraPoints))
            {
                result = CashShopResult.ShortageCash;
                return false;
            }
            foreach (var (nameid, quantity, _) in list)
            {
                if (world.Data.Items.Get(nameid) is not { } id) continue;
                var getAmount = InventoryOps.IsStackable(id) ? quantity : 1;
                for (var j = 0; j < quantity; j += getAmount)
                {
                    var add = InventoryOps.Add(sd, world.Data, new InventoryItem { NameId = nameid, Identify = true }, getAmount);
                    result = add switch
                    {
                        AddItemResult.Success => CashShopResult.Success,
                        AddItemResult.Overweight => CashShopResult.InventoryWeight,
                        AddItemResult.OverItem => CashShopResult.InventoryItemCount,
                        AddItemResult.OverAmount => CashShopResult.OverProductTotalCount,
                        AddItemResult.StackLimit => CashShopResult.RuneOverCount,
                        _ => CashShopResult.Unknown,
                    };
                    // rathena stops here with the points already taken; here the whole purchase is undone
                    if (result != CashShopResult.Success) return false;
                    sd.Send(Result(world, sd, nameid, CashShopResult.Success));
                }
            }
            return true;
        });
        if (ok) return CashShopResult.Success;
        if (result == CashShopResult.Success) result = CashShopResult.ErrorSystem; // the database write failed
        return Fail(world, sd, 0, result);
    }

    private static int Fail(GameWorld world, Player sd, int itemId, int result)
    {
        sd.Send(Result(world, sd, itemId, result));
        return result;
    }
}
