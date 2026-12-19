// Item reform window. Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_item_reform_open 24308-24319, clif_parse_item_reform_close 24321-24325, clif_item_reform_result
// 24327-24342, clif_parse_item_reform_start 24344-24496.
//
// The change runs in EconomyCommit.Run: every check first (as in rathena), then the materials, the reform item
// and the item's new id, refine, cards, grade and options; a failed database write puts memory back.
// Differences: rathena does not touch sd->weight when the item id changes; here the weight follows the new item
// (otherwise a later pc_delitem would subtract the wrong weight). log_pick_pc is not written (no pick log yet).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Items;

public enum ReformOutcome { Ignored, Success, NotEnoughMaterials, WriteFailed }

public static class ItemReformPort
{
    /// <summary>clif_item_reform_open. fromIndex is sd->itemindex when a used reform item opened it, else -1.</summary>
    public static void Open(Player p, int itemId, int fromIndex)
    {
        p.Send(new ZcOpenReformUi { Itid = itemId });
        var st = ItemUiState.Of(p);
        st.ItemReform = itemId;
        st.ItemReformFromIndex = fromIndex;
    }

    /// <summary>clif_parse_item_reform_close.</summary>
    public static void Close(Player p)
    {
        var st = ItemUiState.Of(p);
        st.ItemReform = 0;
        st.ItemReformFromIndex = -1;
    }

    /// <summary>clif_item_reform_result: the client closes the window on success.</summary>
    private static void Result(Player p, int index, byte result)
    {
        p.Send(new ZcItemReformAck { Index = (short)(index + 2), Result = (sbyte)result });
        if (result == 0) Close(p);
    }

    /// <summary>Why a request was ignored (rathena returns without an answer): for the API's result codes.</summary>
    public enum Check { Ok, NotOpen, BadItem, BadBase, Materials }

    /// <summary>clif_parse_item_reform_start (index is the server index).</summary>
    public static ReformOutcome Start(Player p, GameData data, IRandom rnd, IEconomyStore? store, int itemId, int index) =>
        Start(p, data, rnd, store, itemId, index, out _);

    public static ReformOutcome Start(Player p, GameData data, IRandom rnd, IEconomyStore? store, int itemId, int index, out Check why)
    {
        var st = ItemUiState.Of(p);
        why = Check.NotOpen;
        if (st.ItemReform == 0) return ReformOutcome.Ignored;     // Not opened
        if (itemId != st.ItemReform) return ReformOutcome.Ignored; // Item mismatch
        why = Check.BadItem;
        if (index is < 0 or >= InventoryOps.MaxInventory) return ReformOutcome.Ignored;
        var selected = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (selected is null || data.Items.Get(selected.NameId) is not { } oldData) return ReformOutcome.Ignored;
        why = Check.NotOpen;
        if (data.ItemUi.Reforms.Find(st.ItemReform) is not { } reform) return ReformOutcome.Ignored;
        why = Check.BadBase;
        if (!reform.BaseItems.TryGetValue(selected.NameId, out var b)) return ReformOutcome.Ignored;
        if (!selected.Identify) return ReformOutcome.Ignored;               // If target item is not identified
        if (selected.Equip != 0) return ReformOutcome.Ignored;              // If target item is equipped
        if (selected.Refine < b.MinimumRefine) return ReformOutcome.Ignored;
        if (selected.Refine > b.MaximumRefine) return ReformOutcome.Ignored;
        if (!b.CardsAllowed && selected.Cards.Any(c => c != 0)) return ReformOutcome.Ignored;
        if (b.RequiredRandomOptions > 0 && Laphine.OptionCount(selected) < b.RequiredRandomOptions) return ReformOutcome.Ignored;
        if (data.Items.Get(b.ResultItemId) is not { } newData) return ReformOutcome.Ignored;

        // Check if all materials exist (pc_search_inventory: the first stack of each)
        why = Check.Materials;
        var materials = new List<(int Index, int Amount)>();
        foreach (var (materialId, amount) in b.Materials)
        {
            var stack = p.Inventory.Where(i => i.NameId == materialId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();
            if (stack is null || stack.Amount < amount) return ReformOutcome.NotEnoughMaterials;
            materials.Add((stack.Index, amount));
        }
        // If triggered from item: rathena calls pc_delitem on sd->itemindex; here only while that stack is still the reform item
        var fromIndex = st.ItemReformFromIndex;
        var consume = fromIndex >= 0 && p.Inventory.Any(i => i.Index == fromIndex && i.NameId == st.ItemReform && i.Amount > 0);
        var deletes = new List<(int, int)>(materials);
        if (consume) deletes.Add((fromIndex, 1));
        if (!Laphine.Fits(p, deletes, keep: index)) return ReformOutcome.NotEnoughMaterials; // a material is the selected stack
        why = Check.Ok;

        var ok = EconomyCommit.Run(store, [p], () =>
        {
            // Remove the material
            foreach (var (mi, amount) in materials) Laphine.Take(p, data, mi, amount);
            // If triggered from item
            if (consume) Laphine.Take(p, data, fromIndex, 1);

            // Visually remove it from the client
            p.Send(new ZcDeleteItemFromBody { DeleteType = 0, Index = (ushort)(index + 2), Count = 1 });
            b.RandomOptionGroup?.Apply(selected, rnd);
            if (b.RefineChange != 0) selected.Refine = (byte)Math.Clamp(selected.Refine + b.RefineChange, 0, GameConstants.MaxRefine);
            if (b.ClearSlots) selected.Cards = new int[4];   // Remove all cards and socket enchants
            if (b.RemoveEnchantgrade) selected.EnchantGrade = 0;
            selected.NameId = b.ResultItemId;                // Finally change the item id
            p.Status.Weight += (newData.Weight - oldData.Weight) * selected.Amount;
            p.Send(InventoryOps.PickupAck(selected, newData, 1, 0)); // Make it visible for the client again
            if (newData.Weight != oldData.Weight) Status.WeightStatus.Par(p, data);
            Result(p, index, 0);
            return true;
        });
        if (ok) return ReformOutcome.Success;
        st.ItemReform = itemId; // the rolled-back result packet did not close the window
        st.ItemReformFromIndex = fromIndex;
        return ReformOutcome.WriteFailed;
    }
}
