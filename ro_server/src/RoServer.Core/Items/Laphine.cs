// Laphine synthesis and upgrade windows. Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_laphine_synthesis_open 23558-23571, clif_parse_laphine_synthesis_close 23573-23577,
// e_laphine_synthesis_result 23579-23583, clif_laphine_synthesis_result 23585-23596,
// clif_parse_laphine_synthesis 23598-23711, clif_laphine_upgrade_open 23713-23726,
// clif_parse_laphine_upgrade_close 23728-23732, clif_laphine_upgrade_result 23734-23743,
// clif_item_preview 23745-23767, clif_parse_laphine_upgrade 23769-23914.
//
// Every change runs in EconomyCommit.Run: all checks come first (as in rathena), then the deletes and the new
// items; if the database write fails, memory is put back and the client is told "failed".
// Differences: the item that opened the window is recorded at open (rathena compares sd->itemid when the
// request arrives); log_pick_pc is not written (no pick log yet).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Items;

/// <summary>e_laphine_synthesis_result (clif.cpp:23579-23583).</summary>
public enum LaphineSynthesisResult : short { Success = 0, Amount = 5, Item = 7 }

/// <summary>What a Laphine request ended in. Ignored: rathena returns without an answer.</summary>
public enum LaphineOutcome { Ignored, Success, ItemRejected, NotEnough, WriteFailed }

public static class Laphine
{
    // ---- Synthesis ----

    /// <summary>clif_laphine_synthesis_open.</summary>
    public static void OpenSynthesis(Player p, LaphineSynthesis synthesis, bool fromItem)
    {
        var st = ItemUiState.Of(p);
        st.LaphineSynthesis = synthesis.ItemId;
        st.LaphineSynthesisFromItem = fromItem;
        p.Send(new ZcRandomCombineItemUiOpen { ItemId = (uint)synthesis.ItemId });
    }

    /// <summary>clif_parse_laphine_synthesis_close.</summary>
    public static void CloseSynthesis(Player p)
    {
        var st = ItemUiState.Of(p);
        st.LaphineSynthesis = 0;
        st.LaphineSynthesisFromItem = false;
    }

    private static void SynthesisResult(Player p, LaphineSynthesisResult r) => p.Send(new ZcAckRandomCombineItem { Result = (short)r });

    /// <summary>clif_parse_laphine_synthesis. <paramref name="items"/> are (server index, count) as the client sent them.</summary>
    public static LaphineOutcome Synthesis(Player p, GameData data, IRandom rnd, IEconomyStore? store, int itemId, IReadOnlyList<(int Index, int Count)> items)
    {
        var st = ItemUiState.Of(p);
        if (st.LaphineSynthesis == 0) return LaphineOutcome.Ignored;
        if (st.LaphineSynthesis != itemId) return LaphineOutcome.Ignored;
        if (data.ItemUi.Laphine.FindSynthesis(st.LaphineSynthesis) is not { } synthesis) return LaphineOutcome.Ignored;

        // Player sent more or less than actually required
        if (items.Count != synthesis.RequiredRequirements) return LaphineOutcome.Ignored;
        // Check for duplicates
        for (var i = 0; i < items.Count; i++)
            for (var j = i + 1; j < items.Count; j++)
                if (items[i].Index == items[j].Index) return LaphineOutcome.Ignored;

        foreach (var (index, count) in items)
        {
            if (index is < 0 or >= InventoryOps.MaxInventory) return LaphineOutcome.Ignored;
            var item = p.Inventory.FirstOrDefault(i => i.Index == index);
            if (item is null || data.Items.Get(item.NameId) is null) return LaphineOutcome.Ignored;
            if (!synthesis.Requirements.TryGetValue(item.NameId, out var amount)) return Fail(LaphineSynthesisResult.Item);
            if (count != amount) return Fail(LaphineSynthesisResult.Amount);
            if (item.Amount < amount) return Fail(LaphineSynthesisResult.Amount);
            if (item.Refine < synthesis.MinimumRefine) return Fail(LaphineSynthesisResult.Item);
            if (item.Refine > synthesis.MaximumRefine) return Fail(LaphineSynthesisResult.Item);
            if (item.Equip != 0) return Fail(LaphineSynthesisResult.Item);
            if (item.EquipSwitch != 0) return Fail(LaphineSynthesisResult.Item);
        }

        // If triggered from item
        InventoryItem? source = null;
        var consumeSource = false;
        if (st.LaphineSynthesisFromItem)
        {
            source = p.Inventory.Where(i => i.NameId == st.LaphineSynthesis && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault(); // pc_search_inventory
            if (source is null) return Fail(LaphineSynthesisResult.Item);
            consumeSource = !(data.Items.Get(source.NameId)?.NoConsume ?? false);
        }
        var deletes = items.ToList();
        if (consumeSource) deletes.Add((source!.Index, 1));
        // A stack named twice (the recipe given as a material too) must hold both amounts, or nothing is taken
        if (!Fits(p, deletes)) return LaphineOutcome.Ignored;

        var ok = EconomyCommit.Run(store, [p], () =>
        {
            if (consumeSource) Take(p, data, source!.Index, 1);
            foreach (var (index, count) in items) Take(p, data, index, count);
            data.ItemGroups.GiveGroup(synthesis.RewardGroupId, true, p, data, rnd);
            SynthesisResult(p, LaphineSynthesisResult.Success);
            return true;
        });
        if (ok) return LaphineOutcome.Success;
        SynthesisResult(p, LaphineSynthesisResult.Item);
        return LaphineOutcome.WriteFailed;

        LaphineOutcome Fail(LaphineSynthesisResult r)
        {
            SynthesisResult(p, r);
            return r == LaphineSynthesisResult.Amount ? LaphineOutcome.NotEnough : LaphineOutcome.ItemRejected;
        }
    }

    // ---- Upgrade ----

    /// <summary>clif_laphine_upgrade_open.</summary>
    public static void OpenUpgrade(Player p, LaphineUpgrade upgrade, bool fromItem)
    {
        var st = ItemUiState.Of(p);
        st.LaphineUpgrade = upgrade.ItemId;
        st.LaphineUpgradeFromItem = fromItem;
        p.Send(new ZcRandomUpgradeItemUiOpen { ItemId = (uint)upgrade.ItemId });
    }

    /// <summary>clif_parse_laphine_upgrade_close.</summary>
    public static void CloseUpgrade(Player p)
    {
        var st = ItemUiState.Of(p);
        st.LaphineUpgrade = 0;
        st.LaphineUpgradeFromItem = false;
    }

    private static void UpgradeResult(Player p, bool failed) => p.Send(new ZcAckRandomUpgradeItem { Result = (ushort)(failed ? 1 : 0) });

    /// <summary>clif_item_preview: ZC_CHANGE_ITEM_OPTION with the item's new refine, cards and options.</summary>
    public static ZcChangeItemOption Preview(InventoryItem it) => new()
    {
        Index = (short)(it.Index + 2), IsDamaged = (sbyte)(it.Attribute != 0 ? 1 : 0), RefiningLevel = it.Refine, Grade = it.EnchantGrade,
        Slot = new Equipslotinfo { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] },
        OptionData = Options(it),
    };

    /// <summary>clif_add_random_options.</summary>
    public static ItemOptions[] Options(InventoryItem it) => Enumerable.Range(0, 5).Select(k => k < it.Options.Length && it.Options[k].Id != 0
        ? new ItemOptions { Index = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param } : new ItemOptions()).ToArray();

    /// <summary>The number of options up to the last used slot (the requiredRandomOptions check).</summary>
    internal static int OptionCount(InventoryItem it)
    {
        for (var i = Math.Min(it.Options.Length, RandomOptionGroup.MaxOptions) - 1; i >= 0; i--)
            if (it.Options[i].Id != 0) return i + 1;
        return 0;
    }

    /// <summary>clif_parse_laphine_upgrade (index is the server index).</summary>
    public static LaphineOutcome Upgrade(Player p, GameData data, IRandom rnd, IEconomyStore? store, int itemId, int index)
    {
        var st = ItemUiState.Of(p);
        if (st.LaphineUpgrade == 0) return LaphineOutcome.Ignored;
        if (st.LaphineUpgrade != itemId) return LaphineOutcome.Ignored;
        if (data.ItemUi.Laphine.FindUpgrade(st.LaphineUpgrade) is not { } upgrade) return LaphineOutcome.Ignored;
        if (index is < 0 or >= InventoryOps.MaxInventory) return LaphineOutcome.Ignored;
        var item = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (item is null || data.Items.Get(item.NameId) is not { } itemData) return LaphineOutcome.Ignored;

        LaphineOutcome Failed() { UpgradeResult(p, true); return LaphineOutcome.ItemRejected; }
        if (!upgrade.TargetItemIds.Contains(item.NameId)) return Failed();   // Not a valid target item
        if (!item.Identify) return Failed();                                // If target item is not identified
        if (item.Equip != 0) return Failed();                               // If target item is equipped
        if (item.EquipSwitch != 0) return Failed();                         // If target item is in equipswitch
        if (item.Refine < upgrade.MinimumRefine) return Failed();
        if (item.Refine > upgrade.MaximumRefine) return Failed();
        if (!upgrade.CardsAllowed && item.Cards.Any(c => c != 0)) return Failed();
        if (upgrade.RequiredRandomOptions > 0 && OptionCount(item) < upgrade.RequiredRandomOptions) return Failed();

        var source = p.Inventory.Where(i => i.NameId == st.LaphineUpgrade && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault(); // pc_search_inventory
        if (source is null) { UpgradeResult(p, true); return LaphineOutcome.NotEnough; }
        var consume = !(data.Items.Get(source.NameId)?.NoConsume ?? false);
        if (consume && !Fits(p, [(source.Index, 1)], keep: index)) return LaphineOutcome.Ignored; // the ticket is the target

        var ok = EconomyCommit.Run(store, [p], () =>
        {
            if (consume) Take(p, data, source.Index, 1);
            // Visually remove it from the client
            p.Send(new ZcDeleteItemFromBody { DeleteType = 0, Index = (ushort)(index + 2), Count = 1 });
            upgrade.RandomOptionGroup?.Apply(item, rnd);
            if (upgrade.ResultRefine > 0)
                item.Refine = (byte)Math.Max(item.Refine, upgrade.ResultRefine); // absolute refine level change
            else if (upgrade.ResultRefineMaximum > 0)
                item.Refine = (byte)(upgrade.ResultRefineMinimum > 0
                    ? Between(rnd, upgrade.ResultRefineMinimum, upgrade.ResultRefineMaximum) // a minimum can also downgrade
                    : Between(rnd, item.Refine, upgrade.ResultRefineMaximum));              // only upgraded up to the maximum
            else if (upgrade.ResultRefineMinimum > 0)
                item.Refine = (byte)Between(rnd, upgrade.ResultRefineMinimum, GameConstants.MaxRefine);
            // Make it visible for the client again, open a preview, tell the client we are done
            p.Send(InventoryOps.PickupAck(item, itemData, 1, 0));
            p.Send(Preview(item));
            UpgradeResult(p, false);
            return true;
        });
        if (ok) return LaphineOutcome.Success;
        UpgradeResult(p, true);
        return LaphineOutcome.WriteFailed;
    }

    /// <summary>
    /// Whether every (index, amount) can be deleted (amounts of one stack added up) and the stack at keep stays.
    /// Checked before EconomyCommit.Run so the change itself cannot fail half-way.
    /// </summary>
    internal static bool Fits(Player p, IEnumerable<(int Index, int Amount)> deletes, int keep = -1)
    {
        foreach (var g in deletes.GroupBy(d => d.Index))
        {
            var it = p.Inventory.FirstOrDefault(i => i.Index == g.Key);
            var total = g.Sum(d => d.Amount);
            if (it is null || total <= 0 || it.Amount < total || (g.Key == keep && it.Amount == total)) return false;
        }
        return true;
    }

    /// <summary>pc_delitem after Fits: a failure here is a bug, and the throw makes EconomyCommit.Run restore memory.</summary>
    internal static void Take(Player p, GameData data, int index, int amount)
    {
        if (!InventoryOps.Delete(p, data, index, amount)) throw new InvalidOperationException($"delete of {amount} at {index} failed after the check");
    }

    /// <summary>rnd_value (swaps min and max).</summary>
    private static int Between(IRandom rnd, int a, int b) => a > b ? rnd.Between(b, a) : rnd.Between(a, b);
}
