// Account storage (the Kafra storage). The items live in table item with container 2, keyed by account.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/storage.cpp:133-150 storage_storageopen, 158-176 compare_item, 189-205 storage_canAddItem,
//    214-231 storage_canGetItem, 241-293 storage_additem, 302-321 storage_delitem,
//    330-354 storage_storageadd, 363-380 storage_storageget, 459-473 storage_storageclose
//  - src/map/clif.cpp:3158-3240 clif_storagelist, 4885-4895 clif_updatestorageamount,
//    4900-4931 clif_storageitemadded, 4936-4945 clif_storageitemremoved, 4949-4955 clif_storageclose,
//    13620-13645 clif_parse_MoveToKafra, 13652-13667 clif_parse_MoveFromKafra, 13726-13735 clif_parse_CloseKafra
//  - src/map/unit.cpp:3640-3655 (leaving the map closes the storage)
//
// Every move is written at once with the character in one transaction (Items/EconomyCommit.cs); rathena
// marks the storage dirty and saves on close or with the character.
// The guild storage (flag 2) is Items/GuildStorage.cs, cart <-> storage is Items/Cart.cs.
// Left out: premium storages (flag 3), client_sort_storage, VIP storage size, storage passwords,
// splitting the item list into several packets (600 items fit in one).
using System.Runtime.CompilerServices;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>sd->storage plus sd->state.storage_flag for the account storage.</summary>
public sealed class StorageState
{
    private static readonly ConditionalWeakTable<Player, StorageState> States = new();

    public static StorageState Of(Player p) => States.GetValue(p, _ => new StorageState());

    /// <summary>Items; InventoryItem.Index is the storage slot (from 0).</summary>
    public List<InventoryItem> Items { get; } = [];

    /// <summary>storage_flag == 1.</summary>
    public bool Open { get; set; }

    /// <summary>True once the storage was read from the database; a save leaves the rows alone before that.</summary>
    public bool Loaded { get; private set; }

    public void Load(IEnumerable<InventoryItem> items)
    {
        Items.Clear();
        Items.AddRange(items);
        Loaded = true;
    }
}

public static class Storage
{
    public const string Name = "Storage";  // conf/inter_server.yml storage 0 Name
    private const byte InvTypeStorage = 2; // e_inventory_type INVTYPE_STORAGE

    /// <summary>storage_storageopen: 0 opened, 1 already open.</summary>
    public static int Open(Player p, GameData data)
    {
        var st = StorageState.Of(p);
        if (st.Open || GuildStorage.IsOpen(p)) return 1; // Already open? (sd->state.storage_flag: the guild storage counts too)
        if (!p.CanGiveItems(data.Groups)) // check is this GM level is allowed to put items to storage
        {
            Cart.Display(p, "Your GM level doesn't authorize you to perform this action."); // msg_txt 246
            return 1;
        }
        st.Open = true;
        SendList(p, data, st);
        p.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)st.Items.Count, MaxAmount = (ushort)data.Limits.MaxStorage });
        return 0;
    }

    /// <summary>clif_parse_MoveToKafra + storage_storageadd. clientIndex is the inventory index the client sent.</summary>
    public static void Add(MapInstance map, Player p, int clientIndex, int amount)
    {
        if (map.Data is not { } data) return;
        if (Trade.IsTrading(p)) return;
        var index = clientIndex - 2;
        if (index < 0 || index >= InventoryOps.MaxInventory || amount < 1) return;
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is { EquipSwitch: not 0 }) return; // MSI_SWAP_EQUIPITEM_UNREGISTER_FIRST (message not sent)
        var st = StorageState.Of(p);
        if (!st.Open) return;

        // storage_canAddItem
        if (it is null || it.NameId <= 0 || amount > it.Amount) return;
        if (it.Equip != 0) return; // the client does not offer equipped items; rathena relies on that
        if (it.Cards[0] == 0x0100 && it.Attribute == 1) return; // itemdb_ishatched_egg (CARD0_PET)

        // storage_additem, checked before anything changes so the message is not held back with a failed write
        string? refused = null;
        if (data.Items.Get(it.NameId) is { } sd0 && InventoryOps.OverStack(sd0.StackStorage, sd0, amount))
        { } // the stack limit returns before the messages (storage.cpp:251-252); AddItem fails on it
        else if (!ItemViews.Allowed(it, data.Items, ItemTrade.NoStorage, data.Groups.Level(p.GroupId)))
            refused = "This item cannot be stored."; // Check if item is storable. msg_txt 264
        else if (it.Bound > 1 && !p.CanGiveBoundedItems(data.Groups)) // bound > BOUND_ACCOUNT
            refused = "This bounded item cannot be stored there."; // msg_txt 294
        if (refused is not null) Cart.Display(p, refused);

        var ok = refused is null && EconomyCommit.Run(map.World?.Economy, [p], () =>
        {
            var r = AddItem(p, data, st, it, amount);
            if (r != 0) return false;
            InventoryOps.Delete(p, data, index, amount, reason: 0, notify: true); // pc_delitem(sd,index,amount,0,4) — flag 4: no weight message
            return true;
        });
        if (!ok)
        {
            p.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 }); // clif_storageitemremoved(index) with the inventory index, as rathena does
            p.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = 0 });
        }
    }

    /// <summary>clif_parse_MoveFromKafra + storage_storageget. clientIndex is the storage index the client sent.</summary>
    public static void Get(MapInstance map, Player p, int clientIndex, int amount)
    {
        if (map.Data is not { } data) return;
        var st = StorageState.Of(p);
        if (!st.Open) return;
        var index = clientIndex - 1;
        // storage_canGetItem
        if (index < 0) return;
        var it = st.Items.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId <= 0 || amount < 1 || amount > it.Amount) return;

        var flag = AddItemResult.Success;
        var ok = EconomyCommit.Run(map.World?.Economy, [p], () =>
        {
            flag = InventoryOps.Add(p, data, it, amount);
            if (flag != AddItemResult.Success) return false;
            DelItem(p, data, st, index, amount);
            return true;
        });
        if (!ok)
        {
            p.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = 0 });
            var d = data.Items.Get(it.NameId);
            var fail = flag == AddItemResult.Success ? AddItemResult.Invalid : flag; // database failure: tell the client it did not work
            if (d is not null) p.Send(InventoryOps.PickupAck(new InventoryItem { Index = 0 }, d, 0, (byte)fail));
        }
    }

    /// <summary>
    /// clif_refresh_storagewindow, storage_flag 1 (clif.cpp:9812-9816): the list and the count again, so a client that closed
    /// the window without the server's consent gets it back. client_sort_storage is off (storage_sortitem sorts nothing).
    /// </summary>
    public static void Refresh(Player p, GameData data)
    {
        var st = StorageState.Of(p);
        if (!st.Open) return;
        SendList(p, data, st);
        p.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)st.Items.Count, MaxAmount = (ushort)data.Limits.MaxStorage });
    }

    /// <summary>storage_storageclose (CZ_CLOSE_STORE). Nothing to save: every move was written already.</summary>
    public static void Close(Player p)
    {
        var st = StorageState.Of(p);
        if (!st.Open) return;
        st.Open = false;
        p.Send(new ZcCloseStore());
    }

    /// <summary>unit_remove_map: storage_flag = 0 without a packet.</summary>
    public static void Quit(Player p) => StorageState.Of(p).Open = false;

    /// <summary>compare_item.</summary>
    public static bool CompareItem(InventoryItem a, InventoryItem b) =>
        a.NameId == b.NameId && a.Identify == b.Identify && a.Refine == b.Refine && a.Attribute == b.Attribute
        && a.ExpireTime == b.ExpireTime && a.Bound == b.Bound && a.UniqueId == b.UniqueId
        && a.Cards.AsSpan().SequenceEqual(b.Cards);

    /// <summary>storage_additem: 0 ok, 1 failed, 2 no room / stack limit.</summary>
    internal static int AddItem(Player p, GameData data, StorageState st, InventoryItem it, int amount) // also Cart.ToStorage
    {
        if (it.NameId == 0 || amount <= 0) return 1;
        if (data.Items.Get(it.NameId) is not { } d) return 1;
        if (InventoryOps.OverStack(d.StackStorage, d, amount)) return 2; // item stack limitation (storage.cpp:251-252)
        if (InventoryOps.IsStackable(d))
        {
            var same = st.Items.FirstOrDefault(s => CompareItem(s, it));
            if (same is not null)
            {
                if (amount > InventoryOps.MaxAmount - same.Amount || InventoryOps.OverStack(d.StackStorage, d, amount, same.Amount)) return 2; // storage.cpp:267
                same.Amount += amount;
                p.Send(ItemAdded(same, d, same.Index, amount));
                return 0;
            }
        }
        if (st.Items.Count >= data.Limits.MaxStorage) return 2;
        var used = st.Items.Select(s => s.Index).ToHashSet();
        var i = 0;
        while (used.Contains(i)) i++; // ends: fewer items than slots
        var copy = it.Clone();
        copy.DbId = 0;
        copy.Index = i;
        copy.Equip = 0;
        copy.EquipSwitch = 0;
        copy.Amount = amount;
        st.Items.Add(copy);
        p.Send(ItemAdded(copy, d, i, amount));
        p.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)st.Items.Count, MaxAmount = (ushort)data.Limits.MaxStorage });
        return 0;
    }

    /// <summary>storage_delitem.</summary>
    internal static bool DelItem(Player p, GameData data, StorageState st, int index, int amount) // also Cart.FromStorage
    {
        var it = st.Items.FirstOrDefault(i => i.Index == index);
        if (it is null || it.Amount < amount) return false;
        it.Amount -= amount;
        if (it.Amount == 0)
        {
            st.Items.Remove(it);
            if (st.Open) p.Send(new ZcNotifyStoreitemCountinfo { Amount = (ushort)st.Items.Count, MaxAmount = (ushort)data.Limits.MaxStorage });
        }
        if (st.Open) p.Send(new ZcDeleteItemFromStore { Index = (ushort)(index + 1), Amount = (uint)amount });
        return true;
    }

    /// <summary>clif_storageitemadded.</summary>
    private static ZcAddItemToStore ItemAdded(InventoryItem it, ItemData d, int index, int amount) => new()
    {
        Index = (short)(index + 1), Amount = amount, ItemId = (uint)it.NameId, ItemType = (byte)d.ClientType,
        Identified = (byte)(it.Identify ? 1 : 0), Damaged = (byte)it.Attribute, Refine = it.Refine,
        Slot = Slot(it), OptionData = Options(it), Grade = it.EnchantGrade,
    };

    /// <summary>clif_storagelist: ZC_INVENTORY_START / ITEMLIST_NORMAL / ITEMLIST_EQUIP / END with type 2.</summary>
    private static void SendList(Player p, GameData data, StorageState st)
    {
        var normal = new List<NormalitemInfo>();
        var equip = new List<EquipitemInfo>();
        foreach (var it in st.Items.OrderBy(i => i.Index))
        {
            if (data.Items.Get(it.NameId) is not { } d) continue;
            if (!InventoryOps.IsStackable(d))
                equip.Add(new EquipitemInfo
                {
                    Index = (short)(it.Index + 1), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Location = (uint)d.Locations,
                    WearState = it.Equip, RefiningLevel = it.Refine, Slot = Slot(it), HireExpireDate = 0,
                    BindOnEquipType = (ushort)(it.Bound != 0 ? 2 : d.BindOnEquip ? 1 : 0),
                    WItemSpriteNumber = (ushort)((d.Locations & EquipPos.Visible) != 0 ? d.View : 0),
                    OptionCount = (byte)it.Options.Length, OptionData = Options(it), Grade = it.EnchantGrade,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Attribute != 0 ? 2 : 0) | (it.Favorite ? 4 : 0)),
                });
            else
                normal.Add(new NormalitemInfo
                {
                    Index = (short)(it.Index + 1), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Count = (short)it.Amount,
                    WearState = (uint)d.Locations, Slot = Slot(it), HireExpireDate = 0,
                    Flag = (byte)((it.Identify ? 1 : 0) | (it.Favorite ? 2 : 0)),
                });
        }
        SendList(p, Name, normal, equip);
    }

    /// <summary>
    /// The window's list from ZC_INVENTORY_START to ZC_INVENTORY_END, the two item lists in parts: a packet's length is 16
    /// bits, so one holds 963 equipment entries. The client adds them up until the end. Up to MAX_STORAGE (600) it is one
    /// packet each, as in rathena. Sent as one answer: 20,000 equipments are more than a connection may have waiting
    /// otherwise (code review R8-1).
    /// </summary>
    internal static void SendList(Player p, string name, List<NormalitemInfo> normal, List<EquipitemInfo> equip)
    {
        const int part = 900;
        p.SendBulk(
        [
            new ZcInventoryStart { InvType = InvTypeStorage, InvName = Encoding.Latin1.GetBytes(name) },
            .. normal.Chunk(part).Select(items => new ZcInventoryItemlistNormal { InvType = InvTypeStorage, Items = [.. items] }),
            .. equip.Chunk(part).Select(items => new ZcInventoryItemlistEquip { InvType = InvTypeStorage, Items = [.. items] }),
            new ZcInventoryEnd { InvType = InvTypeStorage, Flag = 0 },
        ]);
    }

    internal static Equipslotinfo Slot(InventoryItem it) =>
        new() { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] };

    internal static ItemOptions[] Options(InventoryItem it) => Enumerable.Range(0, 5).Select(k => k < it.Options.Length
        ? new ItemOptions { Index = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param } : new ItemOptions()).ToArray();
}
