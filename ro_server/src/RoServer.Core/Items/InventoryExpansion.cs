// The inventory expansion window (PACKETVER >= 20181219). Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_inventory_expansion_info 23017-23027, clif_inventory_expansion_response 23038-23049,
// clif_parse_inventory_expansion_request 23052-23110, clif_inventory_expansion_result 23121-23135,
// clif_parse_inventory_expansion_confirm 23138-23187, clif_parse_inventory_expansion_reject 23189-23194; the item ids from
// src/map/itemdb.hpp:113-115; pc_setpos clears the window (pc.cpp:6957).
//
// sd->state.inventory_expansion_confirmation is one of pc_cant_act2's windows (pc.hpp:1156-1164, Units/NpcClick.cs).
// Difference on purpose: the item and the new slot count are written in one transaction (EconomyWrite, PRD §3.2 #8);
// rathena deletes the item and calls chrif_save afterwards. A failed write answers FAILED, like a failed pc_delitem.
using System.Runtime.CompilerServices;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class InventoryExpansion
{
    /// <summary>INVENTORY_BASE_SIZE (mmo.hpp:44-46).</summary>
    public const int BaseSize = 100;

    /// <summary>ITEMID_INVENTORY_EX_EVT, ITEMID_INVENTORY_EX_DIS, ITEMID_INVENTORY_EX (itemdb.hpp:113-115).</summary>
    public const int ItemEvt = 25791, ItemDis = 25792, Item = 25793;

    /// <summary>e_inventory_expansion_response / e_inventory_expansion_result (clif.cpp:23029-23035, 23112-23118).</summary>
    public const byte AskConfirmation = 0, Success = 0, Failed = 1, Busy = 2, MissingItem = 3, MaximumReached = 4;

    /// <summary>The items in the order clif_parse_inventory_expansion_request tries them (a std::map, so by item id).</summary>
    private static readonly (int ItemId, int Slots)[] Items = [(ItemEvt, 10), (ItemDis, 10), (Item, 10)];

    private sealed class State
    {
        /// <summary>sd->state.inventory_expansion_confirmation: the item the window asks about, 0 when closed.</summary>
        public int Confirmation;
        /// <summary>sd->state.inventory_expansion_amount.</summary>
        public int Amount;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    /// <summary>sd->state.inventory_expansion_confirmation (0 when the window is not asking).</summary>
    public static int Confirmation(Player p) => States.TryGetValue(p, out var s) ? s.Confirmation : 0;

    /// <summary>pc_setpos (pc.cpp:6957) and clif_parse_inventory_expansion_reject: the window is closed.</summary>
    public static void Reset(Player p)
    {
        if (!States.TryGetValue(p, out var s)) return;
        s.Confirmation = 0;
        s.Amount = 0;
    }

    /// <summary>clif_inventory_expansion_info: ZC_EXTEND_BODYITEM_SIZE with the slots above the base size.</summary>
    public static ZcExtendBodyitemSize Info(Player p) => new() { ExpansionSize = (short)(p.Character.InventorySlots - BaseSize) };

    private static void Response(Player p, byte response) =>
        p.Send(new ZcAckOpenMsgboxExtendBodyitemSize { Result = response, ItemId = (uint)Confirmation(p) });

    private static void Result(Player p, byte result)
    {
        p.Send(new ZcAckExtendBodyitemSize { Result = result });
        Reset(p); // Reset the state tracking
    }

    /// <summary>pc_search_inventory: the lowest index holding the item.</summary>
    private static InventoryItem? Search(Player p, int itemId) =>
        p.Inventory.Where(i => i.NameId == itemId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();

    /// <summary>clif_parse_inventory_expansion_request (CZ_REQ_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE).</summary>
    public static void Request(MapInstance map, Player p)
    {
        // Check if player is dead or busy with other stuff
        if (p.IsDead || NpcClick.CantAct(map, p))
        {
            Response(p, Busy);
            return;
        }
        // Check if the player already reached the maximum
        if (p.Character.InventorySlots >= InventoryOps.MaxInventory)
        {
            Response(p, MaximumReached);
            return;
        }
        var st = States.GetOrCreateValue(p);
        var foundOverLimit = false;
        foreach (var (itemId, slots) in Items)
        {
            if (Search(p, itemId) is null) continue;
            // Found an item: check if the player would exceed the maximum
            if (p.Character.InventorySlots + slots > InventoryOps.MaxInventory)
                foundOverLimit = true;
            else
            {
                foundOverLimit = false;
                st.Confirmation = itemId;
                st.Amount = slots;
                break;
            }
        }
        // Check if an item was found (a confirmation left from an earlier request also counts, as in rathena)
        if (st.Confirmation == 0)
        {
            Response(p, MissingItem);
            return;
        }
        // Check if an item would have been found, but the player would exceed the maximum
        if (foundOverLimit)
        {
            Response(p, MaximumReached);
            return;
        }
        // The player met all requirements => ask him for confirmation
        Response(p, AskConfirmation);
    }

    /// <summary>clif_parse_inventory_expansion_confirm (CZ_REQ_EXTEND_BODYITEM_SIZE).</summary>
    public static void Confirm(MapInstance map, Player p)
    {
        if (Confirmation(p) == 0) return;
        var st = States.GetOrCreateValue(p);
        if (p.IsDead) { Result(p, Busy); return; } // Check if player is dead
        // Check if the player already reached the maximum
        if (p.Character.InventorySlots >= InventoryOps.MaxInventory) { Result(p, MaximumReached); return; }
        // Check if the player has the required item
        if (Search(p, st.Confirmation) is not { } item) { Result(p, MissingItem); return; }
        // Check if the player would exceed the maximum
        if (p.Character.InventorySlots + st.Amount > InventoryOps.MaxInventory) { Result(p, MaximumReached); return; }
        var data = map.Data ?? map.World?.Data;
        if (data is null) { Result(p, Failed); return; }
        var before = p.Character.InventorySlots;
        var amount = st.Amount;
        bool Change()
        {
            // Delete the required item, then increase the slots
            if (!InventoryOps.Delete(p, data, item.Index, 1)) return false;
            p.Character.InventorySlots = (short)(before + amount);
            return true;
        }
        var ok = map.World is { } world ? Economy.EconomyWrite.Run(world, p, Change) : Change();
        if (!ok)
        {
            p.Character.InventorySlots = before;
            Result(p, Failed);
            return;
        }
        // Inform the player of success
        Result(p, Success);
        p.Send(Info(p));
    }

    /// <summary>clif_parse_inventory_expansion_reject (CZ_CLOSE_MSGBOX_EXTEND_BODYITEM_SIZE).</summary>
    public static void Reject(Player p) => Reset(p);
}
