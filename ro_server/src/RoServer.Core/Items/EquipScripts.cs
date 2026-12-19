// The item_db EquipScript / UnEquipScript of equipment and its cards.
// Ported from rathena src/map/pc.cpp:12256-12282 (pc_equipitem: "OnEquip script"), 12357-12382 (pc_unequipitem_sub:
// "OnUnEquip script") and src/map/status.cpp:3918-3924, 4124-4128 (status_calc_pc SCO_FIRST: "Execute equip-script on
// login") (commit 1c33058), GPL-3.0. Left out: itemdb_isNoEquip (map restrictions are not ported, so every script runs)
// and status_calc_pc's "if (!calculating) return 1" after a login script (a script that ends in a new calculation).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Items;

public static class EquipScripts
{
    /// <summary>itemdb_isspecial: CARD0_FORGE, CARD0_CREATE, CARD0_PET (itemdb.hpp:33-35) carry no cards.</summary>
    private static bool IsSpecial(InventoryItem it) => it.Cards.Length > 0 && it.Cards[0] is 0x00FF or 0x00FE or 0x0100;

    /// <summary>The item's own script, then each card's (current_equip_card_id set for the card).</summary>
    public static void Run(Player p, GameData data, InventoryItem it, bool equip)
    {
        if (data.Status.Scripts is not { } runner || data.Items.Get(it.NameId) is not { } d) return;
        var kind = equip ? ItemScriptKind.OnEquip : ItemScriptKind.OnUnequip;
        if (Text(d, equip) is { Length: > 0 }) runner.Run(new ItemScriptCall(p, d, kind, it));
        if (IsSpecial(it)) return;
        foreach (var card in it.Cards)
            if (card != 0 && data.Items.Get(card) is { } cd && Text(cd, equip) is { Length: > 0 })
                runner.Run(new ItemScriptCall(p, cd, kind, it, card));
    }

    /// <summary>
    /// status_calc_pc with SCO_FIRST: the equip scripts of the worn items in EQI order (not the ammo, an item over several
    /// slots once), then those of their cards in the same order.
    /// </summary>
    public static void RunAtLogin(Player p, GameData data)
    {
        if (data.Status.Scripts is not { } runner) return;
        var index = EquipSlots.Index(p);
        var worn = new List<InventoryItem>();
        for (var i = 0; i < EquipSlots.Max; i++)
            if (i != EquipSlots.Ammo && index[i] is { } it && !EquipSlots.IsSame(i, index, it)) worn.Add(it);
        foreach (var it in worn)
            if (data.Items.Get(it.NameId) is { EquipScript.Length: > 0 } d) runner.Run(new ItemScriptCall(p, d, ItemScriptKind.OnEquip, it));
        foreach (var it in worn)
        {
            if (IsSpecial(it)) continue;
            foreach (var card in it.Cards)
                if (card != 0 && data.Items.Get(card) is { EquipScript.Length: > 0 } cd)
                    runner.Run(new ItemScriptCall(p, cd, ItemScriptKind.OnEquip, it, card));
        }
    }

    private static string? Text(ItemData d, bool equip) => equip ? d.EquipScript : d.UnEquipScript;
}
