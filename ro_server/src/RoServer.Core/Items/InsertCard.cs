// Putting a card into a weapon or armour: the list of items that take the card, and the insertion.
// Ported from rathena (commit 1c33058), GPL-3.0: clif_use_card src/map/clif.cpp:7073-7126, clif_insert_card 7134-7143,
// clif_parse_UseCard 13505-13518, clif_parse_InsertCard 13523-13545; pc_insert_card src/map/pc.cpp:5596-5657.
// Left out: log_pick_pc (LOG_TYPE_OTHER).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class InsertCard
{
    /// <summary>itemdb_isspecial: CARD0_FORGE, CARD0_CREATE, CARD0_PET (itemdb.hpp:33-35) carry no cards.</summary>
    private static bool IsSpecial(int card0) => card0 is 0x00FF or 0x00FE or 0x0100;

    /// <summary>The slot the card goes into, or -1 when the item does not take it (the checks clif_use_card and
    /// pc_insert_card share).</summary>
    private static int FreeSlot(InventoryItem it, ItemData? d, ItemData card)
    {
        if (d is null || it.Amount < 1 || d.Type is not (ItemType.Weapon or ItemType.Armor)) return -1;
        if (!it.Identify || it.Equip != 0 || IsSpecial(it.Cards[0])) return -1;
        if ((d.Locations & card.Locations) == 0) return -1; // Not equippable on this part.
        if (d.Type == ItemType.Weapon && card.Locations == EquipPos.HandL) return -1; // Shield card won't go on left weapon.
        // specific accessory-card can only be inserted to specific accessory.
        var side = card.Locations & EquipPos.AccRL;
        if (d.Type == ItemType.Armor && side != 0 && side != EquipPos.AccRL && (d.Locations & EquipPos.AccRL) != side) return -1;
        for (var slot = 0; slot < Math.Min(d.Slots, it.Cards.Length); slot++)
            if (it.Cards[slot] == 0) return slot;
        return -1; // No room
    }

    private static (InventoryItem Item, ItemData Data)? Card(Player sd, GameData data, int clientIndex) =>
        sd.Inventory.FirstOrDefault(i => i.Index == clientIndex - 2) is { Amount: > 0 } it
        && data.Items.Get(it.NameId) is { Type: ItemType.Card } d ? (it, d) : null;

    /// <summary>CZ_REQ_ITEMCOMPOSITION_LIST: sends the items the card fits, or nothing when there is none.</summary>
    public static void List(Player sd, GameData data, int clientCard)
    {
        if (Trade.IsTrading(sd) || Card(sd, data, clientCard) is not { } card) return;
        var pkt = new ZcItemcompositionList();
        foreach (var it in sd.Inventory.OrderBy(i => i.Index))
            if (FreeSlot(it, data.Items.Get(it.NameId), card.Data) >= 0)
                pkt.Items.Add(new ZcItemidentifyListSub { Index = (ushort)(it.Index + 2) }); // client_index
        if (pkt.Items.Count > 0) sd.Send(pkt);
    }

    /// <summary>CZ_REQ_ITEMCOMPOSITION: one card leaves the bag and goes into the first free slot.</summary>
    public static bool Insert(Player sd, GameData data, int clientCard, int clientEquip)
    {
        if (Trade.IsTrading(sd) || Card(sd, data, clientCard) is not { } card) return false;
        if (sd.Inventory.FirstOrDefault(i => i.Index == clientEquip - 2) is not { } target) return false;
        var slot = FreeSlot(target, data.Items.Get(target.NameId), card.Data);
        if (slot < 0) return false;
        // pc_delitem type 1: no delete packet, the client takes the card out itself when the answer says success
        var paid = InventoryOps.Delete(sd, data, card.Item.Index, 1, notify: false);
        if (paid) target.Cards[slot] = card.Data.Id;
        sd.Send(new ZcAckItemcomposition { EquipIndex = (ushort)clientEquip, CardIndex = (ushort)clientCard, Result = (byte)(paid ? 0 : 1) });
        return paid;
    }
}
