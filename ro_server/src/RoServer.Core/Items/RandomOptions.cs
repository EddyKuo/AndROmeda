// Random options on items: what getequiprandomoption, setrandomoption and randomoptgroup do, and applying a group to
// an inventory item. Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: buildin_getequiprandomoption
// 24867-24909, buildin_setrandomoption 24916-24963, buildin_randomoptgroup 27020-27044; the apply itself is
// RandomOptionGroup.Apply (Data/RandomOptionDb.cs).
// Left out: log_pick_pc (no pick log yet).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class RandomOptions
{
    public const int MaxOptions = RandomOptionGroup.MaxOptions; // MAX_ITEM_RDM_OPT

    /// <summary>The five slots of an item (struct item option[MAX_ITEM_RDM_OPT]): missing ones as empty options.</summary>
    public static ItemOption[] Slots(InventoryItem it) =>
        Enumerable.Range(0, MaxOptions).Select(k => k < it.Options.Length
            ? new ItemOption { Id = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param }
            : new ItemOption()).ToArray();

    /// <summary>equip_index_check + pc_checkequip(sd, equip_bitmask[pos]): the item worn at EQI slot pos.</summary>
    public static InventoryItem? Worn(Player p, int equipSlot) =>
        equipSlot is < 0 or >= EquipSlots.Max ? null : p.EquippedAt(EquipSlots.Bitmask[equipSlot]);

    /// <summary>clif_delitem(sd, i, 1, type) + clif_additem(sd, i, 1, 0): the client drops the item and gets it again with its new options.</summary>
    public static void Resend(Player p, ItemData d, InventoryItem it, short deleteType)
    {
        p.Send(new ZcDeleteItemFromBody { DeleteType = deleteType, Index = (ushort)(it.Index + 2), Count = 1 });
        p.Send(InventoryOps.PickupAck(it, d, 1, 0));
    }

    /// <summary>
    /// buildin_setrandomoption on the worn item: pc_unequipitem(flag 2), set the slot, clif_delitem(type 3), clif_additem,
    /// pc_equipitem (status recalculated). False when nothing is worn at the slot.
    /// </summary>
    public static bool SetWorn(Player p, GameData data, int equipSlot, int index, int id, int value, int param)
    {
        if (Worn(p, equipSlot) is not { } it || data.Items.Get(it.NameId) is not { } d) return false;
        var ep = it.Equip;
        InventoryOps.Unequip(p, data, it, notify: true, recalc: false);
        var slots = Slots(it);
        slots[index] = new ItemOption { Id = (short)id, Value = (short)value, Param = (byte)param };
        it.Options = Trim(slots);
        Resend(p, d, it, 3);
        InventoryOps.Equip(p, data, it.Index, ep);
        return true;
    }

    /// <summary>
    /// s_random_opt_group::apply on an inventory item, then the client gets the item again (as clif_parse_laphine_upgrade
    /// and clif_parse_item_reform_start do). A worn item is taken off and put back on so the status follows.
    /// </summary>
    public static bool ApplyGroup(Player p, GameData data, InventoryItem it, RandomOptionGroup group, IRandom rnd)
    {
        if (data.Items.Get(it.NameId) is not { } d) return false;
        var ep = it.Equip;
        if (ep != 0) InventoryOps.Unequip(p, data, it, notify: true, recalc: false);
        group.Apply(it, rnd);
        Resend(p, d, it, 0);
        if (ep != 0) InventoryOps.Equip(p, data, it.Index, ep);
        return true;
    }

    /// <summary>buildin_randomoptgroup: the group applied to an empty item.</summary>
    public static ItemOption[] Roll(RandomOptionGroup group, IRandom rnd)
    {
        var tmp = new InventoryItem();
        group.Apply(tmp, rnd);
        return Slots(tmp);
    }

    /// <summary>Keeps the slots up to the last used one (the rest are empty in rathena's fixed array too).</summary>
    public static ItemOption[] Trim(ItemOption[] slots)
    {
        var n = slots.Length;
        while (n > 0 && slots[n - 1].Id == 0 && slots[n - 1].Value == 0 && slots[n - 1].Param == 0) n--;
        return slots[..n];
    }
}
