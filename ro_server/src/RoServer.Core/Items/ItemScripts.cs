// How Core asks for an item script to run (item_db Script / EquipScript / UnEquipScript).
// Core cannot reference the script layer (PRD §4.1), so the Host hands StatusCalcPort and ItemUse a
// runner; the script's effects come back through the Game API (Status.AddModifier, Status.ItemHeal ...).
// The equipment slots follow rathena (commit 1c33058), GPL-3.0: enum equip_index
// src/map/pc.hpp (EQI_*), equip_bitmask src/map/pc.cpp, pc_is_same_equip_index pc.cpp:15308-15326.
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.Items;

public enum ItemScriptKind
{
    /// <summary>item_db Script run by status_calc_pc for equipment, cards and ammo (bonus ...).</summary>
    Bonus,
    /// <summary>item_db Script of a used item (pc_useitem).</summary>
    Use,
    /// <summary>EquipScript.</summary>
    OnEquip,
    /// <summary>UnEquipScript.</summary>
    OnUnequip,
}

/// <summary>
/// One script run. <see cref="Equip"/> is the item at current_equip_item_index (getrefine, getenchantgrade read
/// it; for a card it is the item the card is in); <see cref="CardId"/> is current_equip_card_id.
/// A random option script (status.cpp:4147-4185) sets <see cref="ScriptText"/> to the option's script and
/// <see cref="OptionIndex"/> to current_equip_opt_index (getrandomoptinfo reads Equip.Options[OptionIndex]); -1 otherwise.
/// </summary>
public sealed record ItemScriptCall(Player Player, ItemData Item, ItemScriptKind Kind, InventoryItem? Equip = null, int CardId = 0,
    string? ScriptText = null, int OptionIndex = -1)
{
    /// <summary>current_equip_opt_index's option, null outside a random option script.</summary>
    public ItemOption? Option => OptionIndex >= 0 && Equip is { } e && OptionIndex < e.Options.Length ? e.Options[OptionIndex] : null;

    public string Script => ScriptText ?? Kind switch
    {
        ItemScriptKind.OnEquip => Item.EquipScript ?? "",
        ItemScriptKind.OnUnequip => Item.UnEquipScript ?? "",
        _ => Item.Script ?? "",
    };
}

/// <summary>Runs item scripts; implemented by the Host over the script layer.</summary>
public interface IItemScriptRunner
{
    void Run(ItemScriptCall call);
}

/// <summary>rathena equip_index (EQI_*) and the matching EQP_* bits.</summary>
public static class EquipSlots
{
    public const int AccL = 0, AccR = 1, Shoes = 2, Garment = 3, HeadLow = 4, HeadMid = 5, HeadTop = 6, Armor = 7, HandL = 8, HandR = 9;
    public const int CostumeHeadTop = 10, CostumeHeadMid = 11, CostumeHeadLow = 12, CostumeGarment = 13, Ammo = 14;
    public const int Max = 21;

    // Ported from rathena src/map/pc.cpp equip_bitmask (commit 1c33058), GPL-3.0
    public static readonly EquipPos[] Bitmask =
    [
        EquipPos.AccL, EquipPos.AccR, EquipPos.Shoes, EquipPos.Garment, EquipPos.HeadLow, EquipPos.HeadMid, EquipPos.HeadTop,
        EquipPos.Armor, EquipPos.HandL, EquipPos.HandR, EquipPos.CostumeHeadTop, EquipPos.CostumeHeadMid, EquipPos.CostumeHeadLow,
        EquipPos.CostumeGarment, EquipPos.Ammo, EquipPos.ShadowArmor, EquipPos.ShadowWeapon, EquipPos.ShadowShield,
        EquipPos.ShadowShoes, EquipPos.ShadowAccR, EquipPos.ShadowAccL,
    ];

    /// <summary>sd->equip_index: the item worn in each EQI slot (null when empty).</summary>
    public static InventoryItem?[] Index(Player p)
    {
        var r = new InventoryItem?[Max];
        for (var i = 0; i < Max; i++) r[i] = p.EquippedAt(Bitmask[i]);
        return r;
    }

    // Ported from rathena src/map/pc.cpp:15308-15326 (commit 1c33058), GPL-3.0
    /// <summary>pc_is_same_equip_index: true when slot eqi holds an item already counted in an earlier slot.</summary>
    public static bool IsSame(int eqi, InventoryItem?[] index, InventoryItem? item)
    {
        if (item is null) return true;
        if (eqi == HandR && index[HandL] == item) return true;
        if (eqi == HeadMid && index[HeadLow] == item) return true;
        if (eqi == HeadTop && (index[HeadMid] == item || index[HeadLow] == item)) return true;
        if (eqi == CostumeHeadMid && index[CostumeHeadLow] == item) return true;
        if (eqi == CostumeHeadTop && (index[CostumeHeadMid] == item || index[CostumeHeadLow] == item)) return true;
        return false;
    }
}
