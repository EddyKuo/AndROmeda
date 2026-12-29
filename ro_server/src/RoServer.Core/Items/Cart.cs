// The merchant cart. Ported from rathena src/map/pc.cpp:6586-6760 (pc_cart_additem,
// pc_cart_delitem, pc_putitemtocart, pc_cartitem_amount, pc_getitemfromcart) and
// 11260-11303 (pc_setcart, NEW_CARTS), src/map/clif.cpp:3242-3302 (clif_cartlist),
// 3304-3312 (clif_clearcart), 7326-7375 (clif_cart_additem, clif_cart_additem_ack),
// 7581-7590 (clif_cart_delitem), 12589-12636 (clif_parse_PutItemToCart,
// clif_parse_GetItemFromCart, clif_parse_RemoveOption) and src/map/status.cpp:3721-3722
// (cart_weight_max) (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - Every move between inventory and cart is written at once, the inventory and the cart in
//   one transaction (Market.Run); rathena saves the cart with the next character save.
// - An item that changes container gets a new database row (DbId 0); rathena has no row ids.
// - The cart is not sorted when it is listed (storage_sortitem) and keeps its free indexes.
// - SC_PUSH_CART is not a status change yet: the cart type lives in CartState and in the
//   char_cart table, the EFST_ON_PUSH_CART icon is sent directly, and others only see it
//   when it is set (not when they walk into sight). The cart speed penalty is not applied.
// The item_db Stack.Cart limit is checked (pc.cpp:6602-6605, 6631).
// pc_istrading / pc_cant_act2 of the client packets: PutRequestBlocked, TakeRequestBlocked (rules47a).
// Left out: hatched eggs,
// bound items (only the account/guild/party check of trade restrictions applies), logging.
using RoServer.Core.Primitives;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>What a player's cart holds (rathena sd->cart, cart_num, cart_weight, SC_PUSH_CART val1).</summary>
public sealed class CartState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, CartState> States = new();

    public static CartState Of(Player p) => States.GetValue(p, _ => new CartState());

    /// <summary>Cart look 1..MAX_CARTS; 0 when the player pushes no cart (pc_iscarton).</summary>
    public int Type { get; set; }
    /// <summary>Items in the cart; Index is the cart index (0..MAX_CART-1).</summary>
    public List<InventoryItem> Items { get; } = [];
    /// <summary>sd->cart_weight, in item_db weight units.</summary>
    public int Weight { get; set; }
    /// <summary>True after the cart list went to the client (the first pc_setcart of a session).</summary>
    public bool Listed { get; set; }
    /// <summary>sd->cart_weight_max as last calculated: 0 until status_calc_cart_weight ran with the cart on (or with
    /// CALCWT_CARTSTATE), so the first pc_setcart of a session sends SP_CARTINFO twice (status.cpp:3741-3742).</summary>
    public int WeightMax { get; set; }
    public bool On => Type > 0;
}

public static class Cart
{
    public const int MaxCart = 100;   // mmo.hpp MAX_CART
    public const int MaxCarts = 13;   // mmo.hpp MAX_CARTS (PACKETVER >= 20191106)
    public const int SkillPushCart = 39;          // MC_PUSHCART
    public const int SkillRemodelingCart = 2475;  // GN_REMODELING_CART
    public const int EfstOnPushCart = 673;        // status.hpp EFST_ON_PUSH_CART

    /// <summary>status.cpp:3721-3722, 3737-3738 sd->cart_weight_max: max_cart_weight (conf/battle/player.conf 8000, kept times 10
    /// by battle_adjust_conf, battle.cpp:8971, since weights are in tenths) + GN_REMODELING_CART * 5000. rAthena sent
    /// ZC_NOTIFY_CARTITEM_COUNTINFO max_weight 80000 where ro_server sent 8000 (acceptance batch 18).</summary>
    // Ported from rathena src/map/battle.cpp:8971 and src/map/status.cpp:3721-3722, 3737-3738 (commit 1c33058), GPL-3.0
    public static int MaxWeight(Player p, GameData data) =>
        data.Battle.Get("max_cart_weight", 8000) * 10 + p.Skills.GetValueOrDefault(SkillRemodelingCart) * 5000;

    /// <summary>clif_cartcount (SP_CARTINFO).</summary>
    public static ZcNotifyCartitemCountinfo CountInfo(Player p, GameData data)
    {
        var st = CartState.Of(p);
        return new ZcNotifyCartitemCountinfo
        {
            CurCount = (short)st.Items.Count, MaxCount = MaxCart, CurWeight = st.Weight, MaxWeight = MaxWeight(p, data),
        };
    }

    /// <summary>clif_cartlist: the whole cart as an inventory list of type INVTYPE_CART (1).</summary>
    public static void SendList(Player p, GameData data)
    {
        foreach (var packet in ItemViews.List(CartState.Of(p).Items.OrderBy(i => i.Index), data.Items, 1)) p.Send(packet);
    }

    /// <summary>Recomputes the cart weight from its items (status_calc_cart_weight CALCWT_ITEM).</summary>
    public static void CalcWeight(Player p, GameData data)
    {
        var st = CartState.Of(p);
        st.Weight = st.Items.Sum(i => (data.Items.Get(i.NameId)?.Weight ?? 0) * i.Amount);
    }

    /// <summary>Called at login with what the database holds (cart type and container 1).</summary>
    public static void Load(Player p, GameData data, int type, IEnumerable<InventoryItem> items)
    {
        var st = CartState.Of(p);
        st.Type = type is >= 1 and <= MaxCarts ? type : 0;
        st.Items.Clear();
        var index = 0;
        foreach (var it in items)
        {
            it.Index = index++;
            st.Items.Add(it);
        }
        st.Listed = false;
        CalcWeight(p, data);
        st.WeightMax = st.On ? MaxWeight(p, data) : 0; // the login status_calc_pc: status_calc_cart_weight only with a cart
        SyncStatus(p); // SC_PUSH_CART comes back with the character (sc_data); the login status_calc_pc sees it
    }

    /// <summary>
    /// Keeps SC_PUSH_CART (val1 = cart type, INFINITE_TICK; status.cpp:10827) in step with the cart, so status_calc_speed
    /// sees pc_iscarton. The icon goes out with the cart packets here (Icon / SendIcon).
    /// </summary>
    internal static void SyncStatus(Player p)
    {
        var type = CartState.Of(p).Type;
        if (type == 0)
        {
            p.Sc.Remove(Status.Sc.PushCart);
            Status.ScDisplay.Remove(p, Status.Sc.PushCart); // status_change_end: status_display_remove (Push_Cart: DisplayPc)
            return;
        }
        if (p.Sc.Get(Status.Sc.PushCart) is { } e) e.Val1 = type;
        else p.Sc.Set(new Status.StatusChangeEntry { Type = Status.Sc.PushCart, Val1 = type, EndTick = Status.StatusChange.Infinite });
        Status.ScDisplay.Add(p, Status.Sc.PushCart, type, 0, 0); // sc_start: status_display_add with val1, the cart type
    }

    /// <summary>
    /// clif_parse_LoadEndAck for a player that pushes a cart: the list, the count and the icon (sc_start SC_PUSH_CART
    /// as status_change_start sends it on login).
    /// </summary>
    public static void OnLoadEnd(Player p, GameData data)
    {
        var st = CartState.Of(p);
        if (!st.On) return;
        if (!st.Listed)
        {
            SendList(p, data);
            st.Listed = true;
        }
        p.Send(CountInfo(p, data));
        p.Send(Icon(p, st.Type));
    }

    // clif_status_change_sub (clif.cpp:6487-6497): 0x0983 only for flag 1 (with display_status_timers), the end is 0x0196
    private static IPacket Icon(Player p, int type) => type > 0
        ? new ZcMsgStateChange3 { Index = EfstOnPushCart, Aid = (uint)p.AccountId, State = 1, Total = 9999, Left = 9999, Val1 = type }
        : new ZcMsgStateChange { Index = EfstOnPushCart, Aid = (uint)p.AccountId, State = 0 };

    /// <summary>
    /// pc_setcart (NEW_CARTS). type 0 removes the cart (ZC_CARTOFF); otherwise the first time sends the list, then the count
    /// and the icon. requireSkill: MC_PUSHCART is needed for any type but 0. The type is written to the database.
    /// </summary>
    public static bool Set(GameWorld world, Player p, int type, bool requireSkill = true)
    {
        if (type is < 0 or > MaxCarts) return false; // Never trust the values sent by the client! [Skotlex]
        if (requireSkill && p.Skills.GetValueOrDefault(SkillPushCart) <= 0 && type != 0) return false; // Push cart is required
        var st = CartState.Of(p);
        var data = world.Data;
        if (type == 0 && !st.On) return false;
        var writes = new MarketWrites();
        writes.CartTypes[p.CharId] = type;
        var ok = Market.Run(world, [p], writes, () =>
        {
            if (type == 0)
            {
                st.Type = 0;
                SendIcon(p, 0); // status_change_end(SC_PUSH_CART), then clif_clearcart (pc.cpp:11279-11280)
                p.Send(new ZcCartoff());
                return true;
            }
            if (!st.On && !st.Listed)
            { // first time, so fill cart data
                SendList(p, data);
                st.Listed = true;
                CalcWeight(p, data);
            }
            if (!st.On) // status_calc_cart_weight(CALCWT_CARTSTATE): SP_CARTINFO when the max weight changed (status.cpp:3741-3742)
            {
                var max = MaxWeight(p, data);
                if (st.WeightMax != max) p.Send(CountInfo(p, data));
                st.WeightMax = max;
            }
            p.Send(CountInfo(p, data));
            st.Type = type;
            SendIcon(p, type);
            return true;
        });
        if (!ok) return false;
        SyncStatus(p);
        // Ported from rathena src/map/pc.cpp:11292-11293 pc_setcart (commit 1c33058), GPL-3.0
        if (p.Skills.GetValueOrDefault(SkillPushCart) < 10)
            Status.StatusNotify.Recalc(p, data); // recalc speed penalty
        return true;
    }

    /// <summary>The cart icon goes to everyone around (status.yml Push_Cart: DisplayPc, SendVal1).</summary>
    private static void SendIcon(Player p, int type)
    {
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, Icon(p, type));
        else p.Send(Icon(p, type));
    }

    /// <summary>pc_cart_additem: adds a copy of item to the cart. On success the client gets ZC_ADD_ITEM_TO_CART and the count.</summary>
    public static AddItemResult Add(Player p, GameData data, InventoryItem item, int amount)
    {
        if (item.NameId == 0 || amount <= 0) return AddItemResult.Invalid;
        if (data.Items.Get(item.NameId) is not { } d) return AddItemResult.Invalid;
        if (InventoryOps.OverStack(d.StackCart, d, amount)) return AddItemResult.StackLimit; // item stack limitation (pc.cpp:6602-6605)
        if (!ItemViews.Allowed(item, data.Items, ItemTrade.NoCart, p.GroupId))
        { // Check item trade restrictions [Skotlex]
            Display(p, "This item cannot be stored."); // msg 264
            return AddItemResult.Invalid;
        }
        var st = CartState.Of(p);
        var w = d.Weight * amount;
        if (w + st.Weight > MaxWeight(p, data)) return AddItemResult.Overweight;

        InventoryItem? slot = null;
        if (InventoryOps.IsStackable(d) && item.ExpireTime is null)
            slot = st.Items.FirstOrDefault(i => i.NameId == item.NameId && i.Bound == item.Bound && i.UniqueId == item.UniqueId
                                                && i.Cards.AsSpan().SequenceEqual(item.Cards));
        if (slot is not null)
        { // item already in cart, stack it
            if (amount > InventoryOps.MaxAmount - slot.Amount || InventoryOps.OverStack(d.StackCart, d, amount, slot.Amount))
                return AddItemResult.OverAmount; // no slot (pc.cpp:6631)
            slot.Amount += amount;
        }
        else
        { // item not stackable or not present, add it
            var index = Enumerable.Range(0, MaxCart).FirstOrDefault(i => st.Items.All(x => x.Index != i), -1);
            if (index < 0) return AddItemResult.OverAmount; // no slot
            slot = item.Clone();
            slot.DbId = 0;
            slot.Index = index;
            slot.Amount = amount;
            slot.Equip = 0;
            st.Items.Add(slot);
        }
        slot.Favorite = false; // clear
        slot.EquipSwitch = 0;
        p.Send(AddedPacket(slot, d, amount));
        st.Weight += w;
        p.Send(CountInfo(p, data));
        return AddItemResult.Success;
    }

    /// <summary>clif_cart_additem.</summary>
    public static ZcAddItemToCart AddedPacket(InventoryItem it, ItemData d, int amount) => new()
    {
        Index = (short)(it.Index + 2), Amount = amount, ItemId = (uint)it.NameId, ItemType = (byte)d.LoadedType, // itemdb_type (clif.cpp:7346)
        Identified = (byte)(it.Identify ? 1 : 0), Damaged = it.Attribute, Refine = it.Refine,
        Slot = ItemViews.Slot(it), OptionData = ItemViews.Options(it), Grade = it.EnchantGrade,
    };

    /// <summary>pc_cart_delitem: quiet skips ZC_DELETE_ITEM_FROM_CART and the count (type 1).</summary>
    public static bool Delete(Player p, GameData data, int index, int amount, bool quiet = false)
    {
        var st = CartState.Of(p);
        var it = st.Items.FirstOrDefault(i => i.Index == index);
        if (it is null || it.Amount < amount || amount <= 0) return false;
        it.Amount -= amount;
        st.Weight -= (data.Items.Get(it.NameId)?.Weight ?? 0) * amount;
        if (it.Amount <= 0) st.Items.Remove(it);
        if (!quiet)
        {
            p.Send(new ZcDeleteItemFromCart { Index = (ushort)(index + 2), Amount = amount });
            p.Send(CountInfo(p, data));
        }
        return true;
    }

    /// <summary>
    /// clif_parse_PutItemToCart + pc_putitemtocart: index is the server inventory index. The move is written before the
    /// client hears of it.
    /// </summary>
    /// <summary>
    /// clif_parse_PutItemToCart (clif.cpp:12590-12591): pc_istrading (an NPC dialog, vending, a buying store or a trade)
    /// or pc_cant_act2 drops the request before the cart is looked at. Only the client packet checks this; scripts and the
    /// Game API call Put directly, as rAthena's pc_putitemtocart callers do.
    /// </summary>
    public static bool PutRequestBlocked(GameWorld world, Player p) =>
        world.NpcScripts?.IsBusy(p.CharId) == true || NpcClick.CantAct2(p); // pc_cant_act2 covers vending, buyingstore and trading

    /// <summary>clif_parse_GetItemFromCart (clif.cpp:12609-12610): pc_cant_act2 drops the request.</summary>
    public static bool TakeRequestBlocked(Player p) => NpcClick.CantAct2(p);

    public static bool Put(GameWorld world, Player p, int index, int amount)
    {
        var st = CartState.Of(p);
        if (TradeState.Of(p).PartnerId != 0 || !st.On) return false; // pc_istrading, pc_iscarton
        if (index is < 0 or >= InventoryOps.MaxInventory) return false; // Invalid index check [Skotlex]
        var data = world.Data;
        var item = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (item is null || item.NameId == 0 || amount < 1 || item.Amount < amount || Vending.IsBusy(p)) return false;
        if (item.EquipSwitch != 0)
        {
            Display(p, "Please remove the item from the equipment swap window first."); // MSI_SWAP_EQUIPITEM_UNREGISTER_FIRST
            return false;
        }
        var failed = AddItemResult.Success;
        var ok = Market.Run(world, [p], new MarketWrites(), () =>
        {
            failed = Add(p, data, item, amount);
            if (failed != AddItemResult.Success) return false;
            InventoryOps.Delete(p, data, index, amount, reason: 5);
            return true;
        });
        if (failed != AddItemResult.Success)
        {
            p.Send(new ZcAckAdditemToCart { Result = (byte)(failed == AddItemResult.OverAmount ? 1 : 0) }); // FAIL_COUNT : FAIL_WEIGHT
            // clif_additem(sd, idx, amount, 0) + clif_delitem: the client shows the stack back where it was
        }
        return ok;
    }

    /// <summary>clif_parse_GetItemFromCart + pc_getitemfromcart: index is the server cart index.</summary>
    public static bool Take(GameWorld world, Player p, int index, int amount)
    {
        var st = CartState.Of(p);
        if (!st.On) return false;
        if (index is < 0 or >= MaxCart) return false; // Invalid index check [Skotlex]
        var data = world.Data;
        var item = st.Items.FirstOrDefault(i => i.Index == index);
        if (item is null || item.NameId == 0 || amount < 1 || item.Amount < amount || Vending.IsBusy(p)) return false;
        var flag = AddItemResult.Success;
        var ok = Market.Run(world, [p], new MarketWrites(), () =>
        {
            var copy = item.Clone();
            flag = InventoryOps.Add(p, data, copy, amount);
            if (flag != AddItemResult.Success) return false;
            Delete(p, data, index, amount);
            return true;
        });
        if (flag != AddItemResult.Success && data.Items.Get(item.NameId) is { } d)
        { // clif_cart_delitem + clif_additem(fail) + clif_cart_additem: the client keeps the item in the cart
            p.Send(new ZcDeleteItemFromCart { Index = (ushort)(index + 2), Amount = amount });
            p.Send(InventoryOps.PickupAck(item, d, amount, (byte)flag));
            p.Send(AddedPacket(item, d, amount));
        }
        return ok;
    }

    private const int Mounts = UnitOption.OptionRiding | UnitOption.OptionFalcon | UnitOption.OptionDragon | UnitOption.OptionMadogear;

    /// <summary>clif_parse_RemoveOption: a mount, falcon or Madogear goes first; without one, the cart (pc_setcart(sd, 0)).</summary>
    // Ported from rathena src/map/clif.cpp:12622-12634 (commit 1c33058), GPL-3.0
    public static bool Remove(GameWorld world, Player p)
    {
        if ((p.Character.Option & Mounts) == 0) return CartState.Of(p).On && Set(world, p, 0);
        ScriptUnits.SetOption(p, world.Data, p.Character.Option & ~Mounts);
        return true;
    }

    public const int SkillChangeCart = 154; // MC_CHANGECART

    /// <summary>
    /// clif_parse_MoveToKafraFromCart + storage_storageaddfromcart: cartClientIndex is the cart index + 2. The storage
    /// must be open (storage_flag 1; the guild storage does not take from the cart, premium storages are not ported). Written with the player at once.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:13672-13696 and src/map/storage.cpp:394-422 (commit 1c33058), GPL-3.0
    public static void ToStorage(GameWorld world, Player p, int cartClientIndex, int amount)
    {
        var data = world.Data;
        if (VendingState.Of(p).Open || !CartState.Of(p).On) return;
        var sst = StorageState.Of(p);
        if (!sst.Open) return;
        if (VendingState.Of(p).Prevend > 0) return; // sd->state.prevend
        var index = cartClientIndex - 2;
        var st = CartState.Of(p);
        // storage_canAddItem
        if (index < 0 || index >= MaxCart) return;
        var it = st.Items.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId <= 0) return; // No item on that spot
        if (amount < 1 || amount > it.Amount) return;
        if (it.Cards[0] == 0x0100 && it.Attribute == 1) return; // itemdb_ishatched_egg (CARD0_PET)

        // storage_additem's checks (storage.cpp:251-262), done before anything changes
        string? refused = null;
        if (!ItemViews.Allowed(it, data.Items, ItemTrade.NoStorage, data.Groups.Level(p.GroupId)))
            refused = "This item cannot be stored."; // msg_txt 264
        else if (it.Bound > 1 && !p.CanGiveBoundedItems(data.Groups))
            refused = "This bounded item cannot be stored there."; // msg_txt 294
        if (refused is not null) Display(p, refused);
        var ok = refused is null && Market.Run(world, [p], new MarketWrites(), () =>
        {
            if (Storage.AddItem(p, data, sst, it, amount) != 0) return false;
            Delete(p, data, index, amount); // pc_cart_delitem(sd,index,amount,0,LOG_TYPE_STORAGE)
            return true;
        });
        if (!ok)
        {
            p.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 }); // clif_storageitemremoved(index, 0)
            p.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = 0 });         // clif_dropitem(index, 0)
        }
    }

    /// <summary>
    /// clif_parse_MoveFromKafraToCart + storage_storagegettocart: storageClientIndex is the storage index + 1.
    /// A refused add answers ZC_ACK_ADDITEM_TO_CART: 0 for an invalid item, 1 otherwise (as rathena does).
    /// </summary>
    // Ported from rathena src/map/clif.cpp:13699-13724 and src/map/storage.cpp:431-455 (commit 1c33058), GPL-3.0
    public static void FromStorage(GameWorld world, Player p, int storageClientIndex, int amount)
    {
        var data = world.Data;
        if (VendingState.Of(p).Open || !CartState.Of(p).On) return;
        var sst = StorageState.Of(p);
        if (!sst.Open) return;
        if (VendingState.Of(p).Prevend > 0) return;
        var index = storageClientIndex - 1;
        // storage_canGetItem
        if (index < 0) return;
        var it = sst.Items.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId <= 0 || amount < 1 || amount > it.Amount) return;

        var flag = AddItemResult.Success;
        var ok = Market.Run(world, [p], new MarketWrites(), () =>
        {
            flag = Add(p, data, it, amount);
            if (flag != AddItemResult.Success) return false;
            Storage.DelItem(p, data, sst, index, amount);
            return true;
        });
        if (!ok)
        {
            p.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 }); // clif_storageitemremoved(index, 0)
            // ADDITEM_INVALID -> ADDITEM_TO_CART_FAIL_WEIGHT (0), else ADDITEM_TO_CART_FAIL_COUNT (1); a failed write counts as invalid
            p.Send(new ZcAckAdditemToCart { Result = (byte)(flag is AddItemResult.Success or AddItemResult.Invalid ? 0 : 1) });
        }
    }

    /// <summary>
    /// clif_parse_ChangeCart (CZ_REQ_CHANGECART): MC_CHANGECART, not in an NPC dialog (RENEWAL: MSI_BUSY), and the
    /// base level the look needs (NEW_CARTS, PACKETVER >= 20191106). False when refused.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:12680-12712 (commit 1c33058), GPL-3.0
    public static bool Change(GameWorld world, Player p, int type)
    {
        if (p.Skills.GetValueOrDefault(SkillChangeCart) < 1) return false;
        if (world.NpcScripts?.IsBusy(p.CharId) == true)
        {
            p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy });
            return false;
        }
        var lv = p.Character.BaseLevel;
        var allowed = (type == 13 && lv > 100) || (type == 9 && lv > 130) || (type == 8 && lv > 120) || (type == 7 && lv > 110)
            || (type == 6 && lv > 100) || (type == 5 && lv > 90) || (type == 4 && lv > 80) || (type == 3 && lv > 65)
            || (type == 2 && lv > 40) || type == 1;
        return allowed && Set(world, p, type);
    }

    internal static void Display(Player p, string text) => p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(text) });
}
