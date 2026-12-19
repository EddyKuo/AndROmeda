// Item combos worn by a player (sd->combos): which item_combos.yml sets are complete, and the equip positions they use.
// Ported from rathena src/map/pc.cpp:11803-11929 (pc_checkcombo) and 11980-12011 (pc_load_combo) (commit 1c33058), GPL-3.0.
// rathena keeps sd->combos up to date on every equip (pc_checkcombo, pc.cpp:12235-12251) and unequip (pc_removecombo,
// 12324-12346); here the list is worked out again, in pc_load_combo order, each time the status is calculated, which
// gives the same set of combos. The order of combos added one by one during play can differ from it, so their scripts
// may run in another order than rathena's.
using RoServer.Core.Data;
using RoServer.Core.Items;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Status;

/// <summary>struct s_combos: the combo and the equip positions of its items (current_equip_combo_pos).</summary>
public readonly record struct WornCombo(ItemCombo Combo, uint Pos);

public static class ItemCombos
{
    private const int MaxSlots = 4; // MAX_SLOTS

    private static bool IsSpecial(InventoryItem it) => it.Cards.Length > 0 && it.Cards[0] is Card0Forge or Card0Create or Card0Pet; // itemdb_isspecial

    /// <summary>pc_load_combo: every worn item, then its cards, adds the combos it completes.</summary>
    public static List<WornCombo> Load(ItemDb items, InventoryItem?[] eqIndex)
    {
        var combos = new List<WornCombo>();
        if (items.Combos.Count == 0) return combos;
        for (var i = 0; i < EquipSlots.Max; i++)
        {
            var it = eqIndex[i];
            if (it is null || items.Get(it.NameId) is not { } id) continue;
            if (items.Combos.Of(id.Id).Count > 0) Check(items, eqIndex, combos, id.Id);
            if (IsSpecial(it)) continue;
            for (var j = 0; j < MaxSlots && j < it.Cards.Length; j++)
            {
                var c = it.Cards[j];
                if (c == 0 || items.Get(c) is null) continue;
                if (items.Combos.Of(c).Count > 0) Check(items, eqIndex, combos, c);
            }
        }
        return combos;
    }

    private struct ItemChk
    {
        public InventoryItem? Idx;
        public int NameId;
        public int[] Card;
    }

    /// <summary>pc_checkcombo: the combos of item <paramref name="itemId"/> whose items are all worn are added.</summary>
    private static int Check(ItemDb items, InventoryItem?[] eqIndex, List<WornCombo> worn, int itemId)
    {
        var success = 0;
        foreach (var itemCombo in items.Combos.Of(itemId))
        {
            if (worn.Any(w => w.Combo.Id == itemCombo.Id)) continue; // Combo already equipped
            var nb = itemCombo.NameIds.Length;
            if (nb < 2) continue; // A combo with less then 2 item?
            var comboIdx = new ItemChk[nb];
            for (var z = 0; z < nb; z++) comboIdx[z].Card = new int[MaxSlots];
            uint pos = 0;
            int j;
            for (j = 0; j < nb; j++)
            {
                var id = itemCombo.NameIds[j];
                var found = false;
                for (var k = 0; k < EquipSlots.Max; k++)
                {
                    var index = eqIndex[k];
                    if (index is null) continue;
                    if (EquipSlots.IsSame(k, eqIndex, index)) continue;
                    if (items.Get(index.NameId) is null) continue;
                    if (items.Get(id)?.Type != ItemType.Card)
                    {
                        if (index.NameId != id) continue;
                        if (j > 0)
                        { // Check if this item not already used
                            var used = false;
                            for (var z = 0; z < nb - 1; z++)
                                if (comboIdx[z].Idx == index && comboIdx[z].NameId == id) { used = true; break; } // Index already recorded
                            if (used) continue;
                        }
                        comboIdx[j].NameId = id;
                        comboIdx[j].Idx = index;
                        pos |= index.Equip;
                        found = true;
                        break;
                    }
                    // Cards and enchants
                    if (IsSpecial(index)) continue;
                    for (var z = 0; z < MaxSlots && z < index.Cards.Length; z++)
                    {
                        if (index.Cards[z] != id) continue;
                        var used = false;
                        if (j > 0)
                            for (var c1 = 0; c1 < nb - 1 && !used; c1++)
                                if (comboIdx[c1].Idx == index && comboIdx[c1].NameId == id)
                                    for (var c2 = 0; c2 < MaxSlots; c2++)
                                        if (comboIdx[c1].Card[c2] == id) { used = true; break; } // Card already recorded (at this same idx)
                        if (used) continue;
                        comboIdx[j].NameId = id;
                        comboIdx[j].Idx = index;
                        comboIdx[j].Card[z] = id;
                        pos |= index.Equip;
                        found = true;
                        break;
                    }
                    // no break here: rathena keeps looking through the other equipment for a card, and a later copy
                    // replaces the recorded index and adds its position too
                }
                if (!found) break; // Unable to found all the IDs for this combo, return
            }
            if (j < nb) continue; // Broke out of the count loop without finding all IDs, move to the next combo
            worn.Add(new WornCombo(itemCombo, pos)); // All items in the combo are matching
            success++;
        }
        return success;
    }
}
