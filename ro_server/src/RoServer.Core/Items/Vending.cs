// Player shops (merchant vending). Ported from rathena src/map/vending.cpp:40-425
// (vending_getuid, vending_closevending, vending_vendinglistreq, vending_calc_tax,
// vending_purchasereq, vending_openvending), src/map/clif.cpp:7596-7790 (clif_openvendingreq,
// clif_showvendingboard, clif_closevendingboard, clif_vendinglist, clif_buyvending,
// clif_openvending_ack, clif_openvending, clif_vendingreport) and 14164-14250
// (clif_parse_CloseVending, clif_parse_VendingListReq, clif_parse_PurchaseReq2,
// clif_parse_OpenVending) (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - A purchase writes buyer and vendor (zeny, inventory, cart) in one transaction and the
//   clients hear of it only after the write (Market.Run); rathena saves both with separate
//   chrif_save calls afterwards (save_settings & CHARSAVE_VENDING).
// - The vendings / vending_items rows (autotrade persistence) are written with the vendor's save: Items/Autotrade.cs.
// Left out: search store (searchstore_queryremote), pc_can_give_items GM checks,
// bound item permissions, cell novending,
// logging, MSI_MERCHANTSHOP_TOTA_LOVER_ZENY_ERR (vending_over_max is yes by default).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>One shop entry (rathena s_vending): a cart index, how many are left and the price.</summary>
public sealed record VendEntry(int CartIndex, int Amount, int Price);

/// <summary>rathena sd->state.prevend / vending, vender_id, vend_num, vending[], message and vended_id.</summary>
public sealed class VendingState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, VendingState> States = new();

    public static VendingState Of(Player p) => States.GetValue(p, _ => new VendingState());

    /// <summary>The shop window is up (MC_VENDING was used); the value is the number of slots it allows.</summary>
    public int Prevend { get; set; }
    public bool Open { get; set; }
    /// <summary>sd->state.pending_vending_ui: the window opens when the cart save is back.</summary>
    public bool PendingUi { get; set; }
    public int VenderId { get; set; }
    public byte[] Title { get; set; } = [];
    public List<VendEntry> Entries { get; } = [];
    /// <summary>The shop whose list this player looks at (sd->vended_id).</summary>
    public int VendedId { get; set; }
}

/// <summary>rathena e_pc_purchase_result_frommc.</summary>
public enum VendResult : byte { Success = 0, NoZeny = 1, Overweight = 2, OutOfStock = 4, Trading = 5, StoreIncorrect = 6, NoSalesInfo = 7 }

public static class Vending
{
    public const int MaxVending = 12;    // map.hpp MAX_VENDING
    public const int SkillVending = 41;  // MC_VENDING
    public const int MessageSize = 80;   // map.hpp MESSAGE_SIZE
    private static int _nextId;

    /// <summary>New shops get ids above id: the highest of the stored ones, whose rows are kept (Autotrade.cs).</summary>
    public static void IdsAfter(int id)
    {
        int now;
        while ((now = Volatile.Read(ref _nextId)) < id) Interlocked.CompareExchange(ref _nextId, id, now);
    }

    /// <summary>The player sells or is about to (pc_putitemtocart and friends refuse then).</summary>
    public static bool IsBusy(Player p) => VendingState.Of(p).Open || VendingState.Of(p).Prevend > 0 || BuyingStoreState.Of(p).Open;

    public static bool IsOpen(Player p) => VendingState.Of(p).Open;

    /// <summary>
    /// What MC_VENDING does when it lands (skill.cpp: sd->state.prevend = 1, clif_openvendingreq(sd, 2 + skill_lv)): the
    /// client opens the shop window with that many slots. For the skill code and the GM / test path.
    /// </summary>
    /// <summary>
    /// skill_vending (skills/merchant/skill_vending.cpp:19-32): a cart with an item that has no database id yet
    /// (ARR_FIND ... items_cart[i].id == 0) is saved first and the window opens when the save is back
    /// (intif_parse_StorageSaved, intif.cpp:3516-3523: clif_clearcart, clif_cartlist, then clif_openvendingreq);
    /// the vending_items rows of @autotrade name the cart items by that id. Otherwise the window opens at once.
    /// </summary>
    // Ported from rathena src/map/skills/merchant/skill_vending.cpp:19-32 and src/map/intif.cpp:3516-3523 (commit 1c33058), GPL-3.0
    public static void Prepare(Player p, int skillLevel)
    {
        var st = VendingState.Of(p);
        if (st.Open) return;
        st.Prevend = Math.Min(2 + skillLevel, MaxVending);
        if (CartState.Of(p).Items.Any(i => i.NameId != 0 && i.DbId == 0) && p.Map is { World.SaveThen: { } save } map)
        {
            st.PendingUi = true;
            save(p, map, () =>
            {
                if (st.Prevend == 0 || st.Open || !p.OnMap) return;
                p.Send(new ZcCartoff()); // clif_clearcart
                if (p.Map?.Data is { } data) Cart.SendList(p, data); // clif_cartlist
                if (!st.PendingUi) return; // Only open the vending UI, if it has not been opened already
                st.PendingUi = false;
                p.Send(new ZcOpenstore { Num = (ushort)st.Prevend });
            });
            return;
        }
        st.PendingUi = false;
        p.Send(new ZcOpenstore { Num = (ushort)st.Prevend });
    }

    /// <summary>clif_showvendingboard to one viewer (a player that comes into sight of an open shop).</summary>
    public static ZcStoreEntry Board(Player vendor) =>
        new() { MakerAid = (uint)vendor.AccountId, StoreName = VendingState.Of(vendor).Title };

    /// <summary>vending_closevending.</summary>
    public static void Close(Player p)
    {
        var st = VendingState.Of(p);
        st.Prevend = 0;
        if (!st.Open) return;
        st.Open = false;
        st.VenderId = 0;
        st.Entries.Clear();
        SearchStore.Publish(p);
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, new ZcDisappearEntry { Gid = (uint)p.Id }, p); // AREA_WOS
    }

    /// <summary>clif_parse_OpenVending: result 0 cancels the prepared shop, otherwise vending_openvending.</summary>
    public static int HandleOpen(GameWorld world, Player p, byte[] title, bool open, IReadOnlyList<(int Index, int Amount, int Price)> items)
    {
        var st = VendingState.Of(p);
        // Ported from rathena src/map/clif.cpp:14229-14252 clif_parse_OpenVending (commit 1c33058), GPL-3.0: a cancel only
        // drops prevend and goes on through the same checks; vending_openvending then fails on !prevend (vending.cpp:304)
        if (!open) st.Prevend = 0;
        if (Status.Manner.Blocks(p, Status.Manner.NoRoom)) return 1; // SC_NOCHAT val1 & MANNER_NOROOM (clif.cpp:14238-14239)
        if (Market.MapFlag(world, p, MapFlags.NoVending))
        {
            Cart.Display(p, Market.NoShopHere); // msg 276
            return 1;
        }
        if (title.Length == 0 || title[0] == 0) return 1; // invalid input
        if (!open) return 1; // vending_openvending: didn't use via the skill
        return OpenShop(world, p, title, items, requirePrevend: true);
    }

    /// <summary>
    /// vending_openvending: items are (client cart index, amount, price). Returns 0 on success, 1 cannot open (dead, not
    /// prepared, trading), 2 no skill or cart, 3 count, 5 an item cannot be sold. requirePrevend false is the GM / API path
    /// that opens without the skill window.
    /// </summary>
    public static int OpenShop(GameWorld world, Player p, byte[] title, IReadOnlyList<(int Index, int Amount, int Price)> items, bool requirePrevend = true)
    {
        var st = VendingState.Of(p);
        var data = world.Data;
        if (p.IsDead || (requirePrevend && st.Prevend == 0) || TradeState.Of(p).PartnerId != 0 || st.Open || BuyingStoreState.Of(p).Open)
            return 1; // can't open vendings lying dead || didn't use via the skill (wpe/hack) || can't have 2 shops at once
        var skillLv = requirePrevend ? p.Skills.GetValueOrDefault(SkillVending) : Math.Max(p.Skills.GetValueOrDefault(SkillVending), MaxVending - 2);
        var cart = CartState.Of(p);
        // skill level and cart check
        if (skillLv == 0 || !cart.On)
        {
            Fail(p);
            return 2;
        }
        // check number of items in shop
        if (items.Count < 1 || items.Count > MaxVending || items.Count > 2 + skillLv)
        { // invalid item count
            Fail(p);
            return 3;
        }
        // filter out invalid items
        var entries = new List<VendEntry>();
        long total = 0;
        var maxValue = data.Battle.Get("vending_max_value", 1000000000);
        foreach (var (clientIndex, amount, value) in items)
        {
            var index = clientIndex - 2; // offset adjustment (client says that the first cart position is 2)
            var it = cart.Items.FirstOrDefault(i => i.Index == index);
            if (index is < 0 or >= Cart.MaxCart // invalid position
                || it is null || it.Amount - amount < 0 // invalid item or insufficient quantity
                //NOTE: official server does not do any of the following checks!
                || !it.Identify // unidentified item
                || it.Attribute == 1 // broken item
                || it.ExpireTime is not null // It should not be in the cart but just in case
                || !ItemViews.Allowed(it, data.Items, ItemTrade.NoTrade, p.GroupId)) // untradeable item
                continue;
            var price = (int)Math.Min((uint)value, (uint)maxValue);
            entries.Add(new VendEntry(index, amount, price));
            total += (long)price * amount;
        }
        // check if the total value of the items plus the current zeny is over the limit
        if (data.Battle.Get("vending_over_max", 1) == 0 && p.Character.Zeny + total > int.MaxValue)
        {
            Fail(p);
            return 1;
        }
        if (entries.Count != items.Count)
        {
            Cart.Display(p, "Some of your items cannot be vended and were removed from the shop."); // msg 266
            Fail(p); // custom reply packet
            return 5;
        }
        if (entries.Count == 0)
        { // no valid item found
            Fail(p); // custom reply packet
            return 5;
        }
        st.Prevend = 0;
        st.Open = true;
        st.VenderId = Interlocked.Increment(ref _nextId);
        st.Entries.Clear();
        st.Entries.AddRange(entries);
        st.Title = title.Length > MessageSize - 1 ? title[..(MessageSize - 1)] : title;
        p.Send(MyItemList(p, data));
        p.Send(new ZcAckOpenstore2 { Result = 0 }); // OPENSTORE2_SUCCESS
        SearchStore.Publish(p);
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, Board(p), p); // clif_showvendingboard: AREA_WOS
        return 0;
    }

    private static void Fail(Player p)
    {
        Skills.UnitSkill.Fail(p, SkillVending);
        VendingState.Of(p).Prevend = 0;
        p.Send(new ZcAckOpenstore2 { Result = 1 }); // OPENSTORE2_FAILED
    }

    /// <summary>clif_openvending: the vendor's own list.</summary>
    public static ZcPcPurchaseMyitemlist MyItemList(Player p, GameData data)
    {
        var cart = CartState.Of(p);
        var packet = new ZcPcPurchaseMyitemlist { Aid = (uint)p.Id };
        foreach (var e in VendingState.Of(p).Entries)
        {
            if (cart.Items.FirstOrDefault(i => i.Index == e.CartIndex) is not { } it || data.Items.Get(it.NameId) is not { } d) continue;
            packet.Items.Add(new ZcPcPurchaseMyitemlistSub
            {
                Price = (uint)e.Price, Index = (short)(e.CartIndex + 2), Amount = (short)e.Amount, ItemType = (byte)d.ClientType,
                ItemId = (uint)it.NameId, Identified = (byte)(it.Identify ? 1 : 0), Damaged = it.Attribute,
                Slot = ItemViews.Slot(it), OptionData = ItemViews.Options(it), Refine = it.Refine, Grade = it.EnchantGrade,
            });
        }
        return packet;
    }

    /// <summary>vending_vendinglistreq: sends the shop of the vendor with account id aid.</summary>
    public static bool ListRequest(MapInstance map, Player p, int aid)
    {
        if (map.Find(aid) is not Player vsd) return false;
        var vst = VendingState.Of(vsd);
        if (!vst.Open) return false; // not vending
        VendingState.Of(p).VendedId = vst.VenderId; // register vending uid
        p.Send(ItemList(p, vsd, map.Data!));
        return true;
    }

    /// <summary>clif_vendinglist.</summary>
    public static ZcPcPurchaseItemlistFrommc ItemList(Player p, Player vsd, GameData data)
    {
        var vst = VendingState.Of(vsd);
        var cart = CartState.Of(vsd);
        var packet = new ZcPcPurchaseItemlistFrommc { Aid = (uint)vsd.AccountId, VenderId = (uint)vst.VenderId };
        foreach (var e in vst.Entries)
        {
            if (cart.Items.FirstOrDefault(i => i.Index == e.CartIndex) is not { } it || data.Items.Get(it.NameId) is not { } d) continue;
            packet.Items.Add(new ZcPcPurchaseItemlistFrommcSub
            {
                Price = (uint)e.Price, Amount = (ushort)e.Amount, Index = (short)(e.CartIndex + 2), ItemType = (byte)d.ClientType,
                ItemId = (uint)it.NameId, Identified = (byte)(it.Identify ? 1 : 0), Damaged = it.Attribute,
                Slot = ItemViews.Slot(it), OptionData = ItemViews.Options(it),
                Location = (uint)d.Locations, ViewSprite = (ushort)d.View, Refine = it.Refine, Grade = it.EnchantGrade,
            });
        }
        return packet;
    }

    /// <summary>vending_calc_tax: vending_tax (out of 10000) on totals of at least vending_tax_min.</summary>
    private static double CalcTax(GameData data, double zeny)
    {
        var tax = data.Battle.Get("vending_tax", 500);
        if (tax != 0 && zeny >= data.Battle.Get("vending_tax_min", 100000000))
            zeny -= zeny * (tax / 10000.0);
        return zeny;
    }

    /// <summary>
    /// clif_parse_PurchaseReq2 + vending_purchasereq: buys (amount, client cart index) entries from the shop of account
    /// aid whose vender id is uid. Returns Success, or why nothing was bought (the buyer was told). The buy window is
    /// closed either way.
    /// </summary>
    public static VendResult Purchase(GameWorld world, MapInstance map, Player sd, int aid, int uid, IReadOnlyList<(int Amount, int Index)> items)
    {
        try { return PurchaseSub(world, map, sd, aid, uid, items); }
        finally { VendingState.Of(sd).VendedId = 0; } // whether it fails or not, the buy window is closed
    }

    private static VendResult PurchaseSub(GameWorld world, MapInstance map, Player sd, int aid, int uid, IReadOnlyList<(int Amount, int Index)> items)
    {
        var data = world.Data;
        if (map.Find(aid) is not Player vsd || !VendingState.Of(vsd).Open || vsd.Id == sd.Id) return VendResult.NoSalesInfo; // invalid shop
        var vst = VendingState.Of(vsd);
        if (vst.VenderId != uid)
        { // shop has changed
            sd.Send(new ZcPcPurchaseResultFrommc { Index = 2, Amount = 0, Result = (byte)VendResult.StoreIncorrect }); // store information was incorrect
            return VendResult.StoreIncorrect;
        }
        if (!SearchStore.QueryRemote(sd, aid) && !MapInstance.InArea(sd.X, sd.Y, vsd.X, vsd.Y)) return VendResult.NoSalesInfo; // shop too far away
        if (items.Count < 1 || items.Count > MaxVending || items.Count > vst.Entries.Count) return VendResult.NoSalesInfo; // invalid amount of purchased items

        var cart = CartState.Of(vsd);
        var blank = ItemViews.InventoryBlank(sd); //number of free cells in the buyer's inventory
        // duplicate item in vending to check hacker with multiple packets
        var left = vst.Entries.Select(e => e.Amount).ToArray();
        var vendList = new int[items.Count];
        double z = 0; // zeny counter
        long w = 0;  // weight counter
        var newSlots = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var (amount, clientIndex) = items[i];
            var idx = clientIndex - 2;
            if (amount <= 0) return VendResult.NoSalesInfo;
            // check of item index in the cart
            if (idx is < 0 or >= Cart.MaxCart) return VendResult.NoSalesInfo;
            var j = vst.Entries.FindIndex(e => e.CartIndex == idx);
            if (j < 0) return VendResult.NoSalesInfo; //picked non-existing item
            vendList[i] = j;
            var it = cart.Items.FirstOrDefault(x => x.Index == idx);
            if (it is null || data.Items.Get(it.NameId) is not { } d) return VendResult.NoSalesInfo;
            z += (double)vst.Entries[j].Price * amount;
            if (z > sd.Character.Zeny || z < 0 || z > int.MaxValue)
            {
                sd.Send(Result(idx, amount, VendResult.NoZeny)); // you don't have enough zeny
                return VendResult.NoZeny;
            }
            if (z + vsd.Character.Zeny > int.MaxValue)
            {
                sd.Send(Result(idx, vst.Entries[j].Amount, VendResult.OutOfStock)); // too much zeny = overflow
                return VendResult.OutOfStock;
            }
            w += (long)d.Weight * amount;
            if (w + sd.Status.Weight > sd.Status.MaxWeight)
            {
                sd.Send(Result(idx, amount, VendResult.Overweight));
                return VendResult.Overweight;
            }
            //Check to see if cart/vend info is in sync.
            if (left[j] > it.Amount) left[j] = it.Amount;
            // here, we check cumulative amounts
            if (left[j] < amount)
            {
                // send more quantity is not a hack (an other player can have buy items just before)
                sd.Send(Result(idx, vst.Entries[j].Amount, VendResult.OutOfStock));
                return VendResult.OutOfStock;
            }
            left[j] -= amount;
            switch (ItemViews.CheckAdd(sd, d, amount))
            {
                case ItemViews.AddCheck.Exist: break; //We'd add this item to the existing one (in buyers inventory)
                case ItemViews.AddCheck.New:
                    newSlots++;
                    if (newSlots > blank) return VendResult.NoSalesInfo; //Buyer has no space in his inventory
                    break;
                case ItemViews.AddCheck.OverAmount: return VendResult.NoSalesInfo; //too many items
            }
        }

        var savedEntries = vst.Entries.ToList();
        var ok = Market.Run(world, [sd, vsd], new MarketWrites(), () =>
        {
            Status.Experience.PayZeny(sd, (int)z);
            Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.SpendZeny, (int)z); // vending.cpp:217
            var paid = CalcTax(data, z);
            Status.Experience.GetZeny(vsd, (int)paid);
            for (var i = 0; i < items.Count; i++)
            {
                var (amount, clientIndex) = items[i];
                var idx = clientIndex - 2;
                var e = vst.Entries[vendList[i]];
                var it = cart.Items.First(x => x.Index == idx);
                // vending item
                if (InventoryOps.Add(sd, data, it, amount) != AddItemResult.Success)
                    throw new InvalidOperationException("vending: the checked item did not fit"); // rolled back by Market.Run
                vst.Entries[vendList[i]] = e with { Amount = e.Amount - amount };
                Cart.Delete(vsd, data, idx, amount);
                var zeny = CalcTax(data, (double)e.Price * amount);
                vsd.Send(new ZcDeleteitemFromMcstore2
                {
                    Index = (ushort)(idx + 2), Amount = (ushort)amount, BuyerCid = (uint)sd.CharId,
                    Date = (uint)WallClock.Of(sd).UnixSeconds(), Zeny = (int)zeny,
                });
                //print buyer's name
                if (data.Battle.Get("buyer_name", 1) != 0)
                    Cart.Display(vsd, $"{sd.Character.Name} has bought your item(s)."); // msg 265 (clif_messagecolor)
            }
            return true;
        });
        if (!ok)
        {
            vst.Entries.Clear();
            vst.Entries.AddRange(savedEntries);
            sd.Send(Result(items[0].Index - 2, items[0].Amount, VendResult.NoSalesInfo));
            return VendResult.NoSalesInfo;
        }
        // compact the vending list
        vst.Entries.RemoveAll(e => e.Amount == 0);
        SearchStore.Publish(vsd);
        Autotrade.AfterSale(vsd); // vending.cpp:276-283: an autotrader with nothing left closes and leaves (Items/Autotrade.cs)
        return VendResult.Success;
    }

    private static ZcPcPurchaseResultFrommc Result(int index, int amount, VendResult result) =>
        new() { Index = (ushort)(index + 2), Amount = (ushort)amount, Result = (byte)result };
}
