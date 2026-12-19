// Broken items (item attribute 1): finding them (getbrokenid) and repairing them (repair, repairall, and the shared
// step BS_REPAIRWEAPON / skill_repairweapon uses).
// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(getbrokenid) 9422-9446,
// BUILDIN_FUNC(repair) 9452-9476, BUILDIN_FUNC(repairall) 9481-9505; itemdb_ishatched_egg itemdb.cpp:3334-3338 (a
// hatched pet egg also has attribute 1 and is not a broken item); the repair step of skill_repairweapon
// skill.cpp ("item->attribute = 0; clif_equiplist(target_sd);"); clif_equiplist clif.cpp:3153-3156 (the whole
// inventory list); clif_produceeffect clif.cpp:8195-8209; clif_misceffect NOTIFYEFFECT_REFINE_SUCCESS (clif.hpp:809).
// clif_produceeffect's clif_solved_charname is left out (the client knows its own name).
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Items;

public static class BrokenItems
{
    /// <summary>NOTIFYEFFECT_REFINE_SUCCESS (clif.hpp:809).</summary>
    private const uint NotifyEffectRefineSuccess = 3;

    /// <summary>itemdb_ishatched_egg.</summary>
    public static bool IsHatchedEgg(InventoryItem it) => it.Cards.Length > 0 && it.Cards[0] == Card0Pet && it.Attribute == 1;

    /// <summary>attribute == 1 and not a hatched egg.</summary>
    public static bool IsBroken(InventoryItem it) => it.NameId != 0 && it.Attribute == 1 && !IsHatchedEgg(it);

    /// <summary>The broken items in inventory order (MAX_INVENTORY index order, as the script commands count them).</summary>
    public static IEnumerable<InventoryItem> Broken(Player sd) => sd.Inventory.Where(IsBroken).OrderBy(i => i.Index);

    /// <summary>getbrokenid: the item id of the num-th broken item (1-based); 0 when there are fewer.</summary>
    public static int BrokenId(Player sd, int num) => num < 1 ? 0 : Broken(sd).Skip(num - 1).FirstOrDefault()?.NameId ?? 0;

    /// <summary>
    /// The repair itself, shared by the script commands and BS_REPAIRWEAPON: clears the broken flag, recalculates the
    /// status when the item is worn and sends the inventory list again (clif_equiplist). False when the item is not
    /// broken. Runs on the player's map actor.
    /// </summary>
    public static bool Repair(Player target, GameData data, InventoryItem it, bool sendList = true)
    {
        if (!IsBroken(it) || !target.Inventory.Contains(it)) return false;
        it.Attribute = 0; // clear broken state
        if (it.Equip != 0) Status.StatusNotify.Recalc(target, data);
        if (sendList) EnterSequence.SendInventory(target, data.Items);
        return true;
    }

    /// <summary>repair: the num-th broken item (1-based) is repaired, with the forge and refine effects. False for none.</summary>
    public static bool RepairNth(Player sd, GameData data, int num)
    {
        if (num < 1 || Broken(sd).Skip(num - 1).FirstOrDefault() is not { } it) return false;
        Repair(sd, data, it);
        Skills.ProduceMix.Effect(sd, 0, it.NameId);
        Status.Experience.MiscEffect(sd, NotifyEffectRefineSuccess);
        return true;
    }

    /// <summary>repairall: every broken item; one inventory list and one refine effect at the end. Value = items repaired.</summary>
    public static int RepairAll(Player sd, GameData data)
    {
        var count = 0;
        foreach (var it in Broken(sd).ToList())
        {
            Repair(sd, data, it, sendList: false);
            Skills.ProduceMix.Effect(sd, 0, it.NameId);
            count++;
        }
        if (count > 0)
        {
            Status.Experience.MiscEffect(sd, NotifyEffectRefineSuccess);
            EnterSequence.SendInventory(sd, data.Items);
        }
        return count;
    }
}
