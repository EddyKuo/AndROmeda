// How an item is described to the client in the cart, vending, buying store
// and mail packets: clif_addcards, clif_add_random_options, clif_item_normal and
// clif_item_equip (upstream/rathena/src/map/clif.cpp, commit 1c33058, GPL-3.0).
// The inventory list keeps its own copy in World/EnterSequence.cs.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class ItemViews
{
    /// <summary>clif_addcards: the four card slots as they are stored.</summary>
    public static Equipslotinfo Slot(InventoryItem it) =>
        new() { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] };

    /// <summary>clif_add_random_options: MAX_ITEM_OPTIONS (5) entries, empty ones zero.</summary>
    public static ItemOptions[] Options(InventoryItem it) => Enumerable.Range(0, 5).Select(k => k < it.Options.Length
        ? new ItemOptions { Index = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param }
        : new ItemOptions()).ToArray();

    /// <summary>clif_item_normal for a list entry at client index (server index + 2).</summary>
    public static NormalitemInfo Normal(InventoryItem it, ItemData d) => new()
    {
        Index = (short)(it.Index + 2), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Count = (short)it.Amount,
        WearState = (uint)d.Locations, Slot = Slot(it), HireExpireDate = 0,
        Flag = (byte)((it.Identify ? 1 : 0) | (it.Favorite ? 2 : 0)),
    };

    /// <summary>clif_item_equip for a list entry at client index (server index + 2).</summary>
    public static EquipitemInfo Equip(InventoryItem it, ItemData d) => new()
    {
        Index = (short)(it.Index + 2), Itid = (uint)it.NameId, Type = (byte)d.ClientType, Location = (uint)d.Locations,
        WearState = it.Equip, Slot = Slot(it), HireExpireDate = 0, BindOnEquipType = (ushort)(it.Bound != 0 ? 2 : d.BindOnEquip ? 1 : 0),
        WItemSpriteNumber = (ushort)((d.Locations & EquipPos.Visible) != 0 ? d.View : 0),
        OptionCount = (byte)it.Options.Length, OptionData = Options(it),
        RefiningLevel = it.Refine, Grade = it.EnchantGrade,
        Flag = (byte)((it.Identify ? 1 : 0) | (it.Attribute != 0 ? 2 : 0) | (it.Favorite ? 4 : 0)),
    };

    /// <summary>
    /// clif_cartlist / clif_inventorylist shape for any item list: ZC_INVENTORY_START, the normal and the equipment
    /// list, ZC_INVENTORY_END, all with the same inventory type (0 inventory, 1 cart, 2 storage).
    /// </summary>
    public static IEnumerable<IPacket> List(IEnumerable<InventoryItem> items, ItemDb db, byte invType)
    {
        yield return new ZcInventoryStart { InvType = invType, InvName = [] };
        var normal = new List<NormalitemInfo>();
        var equip = new List<EquipitemInfo>();
        foreach (var it in items)
        {
            if (db.Get(it.NameId) is not { } d) continue;
            if (!InventoryOps.IsStackable(d)) equip.Add(Equip(it, d)); // Non-stackable (Equippable)
            else normal.Add(Normal(it, d)); // Stackable (Normal)
        }
        if (normal.Count > 0) yield return new ZcInventoryItemlistNormal { InvType = invType, Items = normal };
        if (equip.Count > 0) yield return new ZcInventoryItemlistEquip { InvType = invType, Items = equip };
        yield return new ZcInventoryEnd { InvType = invType, Flag = 0 };
    }

    /// <summary>itemdb_isrestricted with one of the itemdb_can*_sub checks: the item and every card in it.</summary>
    public static bool Allowed(InventoryItem it, ItemDb db, ItemTrade flag, int groupLevel)
    {
        bool Ok(ItemData? d) => d is not null && ((d.Trade & flag) == 0 || groupLevel >= d.TradeOverride);
        var data = db.Get(it.NameId);
        if (!Ok(data)) return false;
        // itemdb_isspecial(card[0]): forged, created and pet eggs carry no cards (CARD0_FORGE 0x00FF, CARD0_CREATE 0x00FE, CARD0_PET 0x0100)
        if (data!.Slots == 0 || it.Cards[0] is 0x00FF or 0x00FE or 0x0100) return true;
        for (var i = 0; i < data.Slots && i < it.Cards.Length; i++)
            if (it.Cards[i] != 0 && !Ok(db.Get(it.Cards[i]))) return false;
        return true;
    }

    public enum AddCheck { Exist, New, OverAmount }

    /// <summary>pc_checkadditem (pc.cpp:5729-5763, with the item_db Stack.Inventory limit).</summary>
    public static AddCheck CheckAdd(Player p, ItemData d, int amount)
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
    public static int InventoryBlank(Player p) =>
        p.Character.InventorySlots - p.Inventory.Count(i => i.NameId != 0 && i.Index < p.Character.InventorySlots);

    /// <summary>item_data::inventorySlotNeeded: stackable items need one slot, others one per item.</summary>
    public static int SlotsNeeded(ItemData d, int amount) => InventoryOps.IsStackable(d) ? 1 : amount;
}
