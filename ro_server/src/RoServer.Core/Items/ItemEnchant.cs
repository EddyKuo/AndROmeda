// The enchant window (script command item_enchant): random, perfect and upgrade enchants into the free card slots,
// and resetting them. Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_enchantwindow_open 24498-24518, clif_enchantwindow_result 24520-24537, clif_parse_enchant_basecheck
// 24539-24572, clif_parse_enchantwindow_general 24574-24701, _perfect 24703-24801, _upgrade 24803-24898,
// _reset 24900-25016, _close 25018-25022; pc_getpercentweight (pc.hpp).
// Differences on purpose: the checks run first and the zeny, materials and card change are made all at once and
// written in one transaction (EconomyCommit, PRD §3.2 #8); rathena pays and deletes one by one and returns
// silently if a pc_delitem fails half-way. The client is answered after the write; a failed write rolls everything
// back and answers "failed".
// Left out: log_pick_pc (LOG_TYPE_ENCHANT), the PACKETVER switches (fixed at 20260219).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>What an enchant window request did. Rejected requests change nothing and (like rathena) send nothing,
/// except GradeNotAllowed, which shows rathena's msg 829 and a failure.</summary>
public enum EnchantOutcome
{
    Success, Failed, NotOpen, UnknownGroup, InvalidItem, NotAllowed, GradeNotAllowed, NotEnoughZeny, NotEnoughItems, StoreFailed,
}

public readonly record struct EnchantAttempt(EnchantOutcome Outcome, int EnchantItemId = 0);

public static class ItemEnchant
{
    /// <summary>out_ui_type OUT_UI_ENCHANT (clif.hpp:1424); e_clif_messages (clif.hpp:674-680).</summary>
    public const byte OutUiEnchant = 10;
    public const int MsiEnchantFailedOverWeight = 3837, MsiEnchantSuccess = 3857, MsiEnchantFailed = 3858;
    /// <summary>color_table[COLOR_RED]: 0xFF0000 as BGR (clif.cpp:25856-25871).</summary>
    public const uint ColorRedBgr = 0x0000FF;

    /// <summary>clif_enchantwindow_open: false (and MSI_ENCHANT_FAILED_OVER_WEIGHT) when 70% or more of the weight is used.</summary>
    public static bool Open(Player p, long group)
    {
        var st = ItemUiState.Of(p);
        if (WeightStatus.Percent(p) >= 70) // pc_getpercentweight (clif.cpp:24501)
        {
            p.Send(new ZcMsgColor { MsgId = MsiEnchantFailedOverWeight, Color = ColorRedBgr });
            st.ItemEnchantIndex = 0;
            return false;
        }
        p.Send(new ZcUiOpenV3 { UiType = OutUiEnchant, Data = (ulong)group });
        st.ItemEnchantIndex = group;
        return true;
    }

    /// <summary>clif_parse_enchantwindow_close.</summary>
    public static void Close(Player p) => ItemUiState.Of(p).ItemEnchantIndex = 0;

    /// <summary>clif_enchantwindow_result: also closes the window state.</summary>
    public static void Result(Player p, bool success, int enchant = 0)
    {
        p.Send(new ZcResponseEnchant { MsgId = success ? MsiEnchantSuccess : MsiEnchantFailed, Itid = (uint)enchant });
        ItemUiState.Of(p).ItemEnchantIndex = 0;
    }

    /// <summary>pc_search_inventory: the first stack (by index) of the item.</summary>
    public static InventoryItem? Search(Player p, int nameId) =>
        p.Inventory.Where(i => i.NameId == nameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();

    /// <summary>The stacks and amounts that pay for materials (each must be in its first stack); null when short.</summary>
    public static Dictionary<InventoryItem, int>? FindMaterials(Player p, IReadOnlyDictionary<int, int> materials)
    {
        var found = new Dictionary<InventoryItem, int>();
        foreach (var (id, amount) in materials)
        {
            if (Search(p, id) is not { } stack || stack.Amount < amount) return null;
            found[stack] = amount;
        }
        return found;
    }

    /// <summary>pc_payzeny then pc_delitem for each material (all checked before).</summary>
    public static void Pay(Player p, GameData data, int zeny, Dictionary<InventoryItem, int> materials)
    {
        if (zeny > 0) Status.Experience.PayZeny(p, zeny);
        foreach (var (stack, amount) in materials) InventoryOps.Delete(p, data, stack.Index, amount);
    }

    /// <summary>clif_parse_enchant_basecheck.</summary>
    private static bool BaseCheck(InventoryItem it, ItemEnchantEntry enchant)
    {
        if (it.Equip != 0 || it.EquipSwitch != 0 || it.Attribute != 0) return false;
        if (!enchant.TargetItemIds.Contains(it.NameId)) return false;
        if (it.Refine < enchant.MinimumRefine || it.EnchantGrade < enchant.MinimumEnchantgrade) return false;
        if (!enchant.AllowRandomOptions && it.Options.Any(o => o.Id != 0)) return false;
        return true;
    }

    /// <summary>The common start of the four requests: window, item, entry and base check.</summary>
    private static EnchantOutcome Target(Player p, GameData data, long group, int index, out InventoryItem? it, out ItemData? d, out ItemEnchantEntry? enchant)
    {
        it = null; d = null; enchant = null;
        if (ItemUiState.Of(p).ItemEnchantIndex != group) return EnchantOutcome.NotOpen;
        it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (index is < 0 or >= InventoryOps.MaxInventory || it is null || (d = data.Items.Get(it.NameId)) is null) return EnchantOutcome.InvalidItem;
        enchant = data.ItemUi.Enchants.Find(group);
        if (enchant is null) return EnchantOutcome.UnknownGroup;
        return EnchantOutcome.Success;
    }

    /// <summary>enchant->order: the first slot of the order with no card; -1 when every one is taken.</summary>
    private static int NextSlot(InventoryItem it, ItemEnchantEntry enchant)
    {
        foreach (var slot in enchant.Order)
            if (it.Cards[slot] == 0) return slot;
        return -1;
    }

    /// <summary>Runs pay-and-change in one transaction; StoreFailed when the write failed (everything rolled back).</summary>
    private static bool Commit(IEconomyStore? store, Player p, Action change) => EconomyCommit.Run(store, [p], () => { change(); return true; });

    /// <summary>clif_parse_enchantwindow_general: a random enchant from the slot's list for the item's enchant grade.</summary>
    public static EnchantAttempt General(Player p, GameData data, IEconomyStore? store, IRandom rnd, long group, int index)
    {
        var o = Target(p, data, group, index, out var it, out var d, out var enchant);
        if (o != EnchantOutcome.Success) return new(o);
        if (!BaseCheck(it!, enchant!)) return new(EnchantOutcome.NotAllowed);
        var slot = NextSlot(it!, enchant!);
        if (slot < 0 || slot < d!.Slots) return new(EnchantOutcome.NotAllowed);
        if (enchant!.Slots.GetValueOrDefault(slot) is not { } es) return new(EnchantOutcome.NotAllowed);
        if (es.Normal.GetValueOrDefault(it!.EnchantGrade) is not { } forGrade)
        {
            // clif_messagecolor(sd, color_table[COLOR_RED], msg_txt(sd, 829), false, SELF)
            p.Send(new ZcNpcChat { Gid = (uint)p.Id, Color = ColorRedBgr, Message = System.Text.Encoding.Latin1.GetBytes("Enchanting is not possible for your item's enchant grade.\0") });
            Result(p, false);
            return new(EnchantOutcome.GradeNotAllowed);
        }
        if (p.Character.Zeny < es.NormalZeny) return new(EnchantOutcome.NotEnoughZeny);
        if (FindMaterials(p, es.NormalMaterials) is not { } materials) return new(EnchantOutcome.NotEnoughItems);

        // Rolled before the change so the transaction holds the final state.
        var chance = es.NormalChance;
        for (var i = 0; i <= ItemEnchantDb.MaxEnchantgrade; i++) chance += es.EnchantgradeChanceIncrease[i];
        var failed = chance < 100000 && rnd.Between(0, 100000) > chance;
        var enchantId = 0;
        if (!failed && forGrade.Enchants.Count > 0)
        {
            var maximum = 3 * es.Normal.Count;
            for (var i = 0; i < maximum && enchantId == 0; i++)
            {
                var pick = forGrade.Enchants[rnd.Between(0, forGrade.Enchants.Count - 1)]; // util::umap_random
                if (rnd.Between(0, 10000) < pick.Chance) enchantId = pick.ItemId;
            }
            if (enchantId == 0) enchantId = forGrade.Enchants[rnd.Between(0, forGrade.Enchants.Count - 1)].ItemId;
        }
        var target = it;
        if (!Commit(store, p, () =>
            {
                Pay(p, data, es.NormalZeny, materials);
                if (!failed) target.Cards[slot] = enchantId;
            }))
        {
            Result(p, false);
            return new(EnchantOutcome.StoreFailed);
        }
        Result(p, !failed, failed ? 0 : enchantId);
        return failed ? new(EnchantOutcome.Failed) : new(EnchantOutcome.Success, enchantId);
    }

    /// <summary>clif_parse_enchantwindow_perfect: the chosen enchant for its price.</summary>
    public static EnchantAttempt Perfect(Player p, GameData data, IEconomyStore? store, long group, int index, int enchantItemId)
    {
        var o = Target(p, data, group, index, out var it, out var d, out var enchant);
        if (o != EnchantOutcome.Success) return new(o);
        if (!BaseCheck(it!, enchant!)) return new(EnchantOutcome.NotAllowed);
        var slot = NextSlot(it!, enchant!);
        if (slot < 0 || slot < d!.Slots) return new(EnchantOutcome.NotAllowed);
        if (enchant!.Slots.GetValueOrDefault(slot) is not { } es) return new(EnchantOutcome.NotAllowed);
        if (es.Perfect.GetValueOrDefault(enchantItemId) is not { } perfect) return new(EnchantOutcome.NotAllowed);
        if (p.Character.Zeny < perfect.Zeny) return new(EnchantOutcome.NotEnoughZeny);
        if (FindMaterials(p, perfect.Materials) is not { } materials) return new(EnchantOutcome.NotEnoughItems);
        var target = it!;
        if (!Commit(store, p, () => { Pay(p, data, perfect.Zeny, materials); target.Cards[slot] = perfect.ItemId; }))
        {
            Result(p, false);
            return new(EnchantOutcome.StoreFailed);
        }
        Result(p, true, perfect.ItemId);
        return new(EnchantOutcome.Success, perfect.ItemId);
    }

    /// <summary>clif_parse_enchantwindow_upgrade: replaces the enchant in slot with its upgrade.</summary>
    public static EnchantAttempt Upgrade(Player p, GameData data, IEconomyStore? store, long group, int index, int slot)
    {
        var o = Target(p, data, group, index, out var it, out var d, out var enchant);
        if (o != EnchantOutcome.Success) return new(o);
        if (!BaseCheck(it!, enchant!)) return new(EnchantOutcome.NotAllowed);
        if (slot is < 0 or >= ItemEnchantDb.MaxSlots || slot < d!.Slots || it!.Cards[slot] == 0) return new(EnchantOutcome.NotAllowed);
        if (enchant!.Slots.GetValueOrDefault(slot) is not { } es) return new(EnchantOutcome.NotAllowed);
        if (es.Upgrades.GetValueOrDefault(it.Cards[slot]) is not { } upgrade) return new(EnchantOutcome.NotAllowed);
        if (p.Character.Zeny < upgrade.Zeny) return new(EnchantOutcome.NotEnoughZeny);
        if (FindMaterials(p, upgrade.Materials) is not { } materials) return new(EnchantOutcome.NotEnoughItems);
        var target = it;
        if (!Commit(store, p, () => { Pay(p, data, upgrade.Zeny, materials); target.Cards[slot] = upgrade.UpgradeItemId; }))
        {
            Result(p, false);
            return new(EnchantOutcome.StoreFailed);
        }
        Result(p, true, upgrade.UpgradeItemId);
        return new(EnchantOutcome.Success, upgrade.UpgradeItemId);
    }

    /// <summary>clif_parse_enchantwindow_reset: clears every enchant slot (after the item's own card slots).</summary>
    public static EnchantAttempt Reset(Player p, GameData data, IEconomyStore? store, IRandom rnd, long group, int index)
    {
        var o = Target(p, data, group, index, out var it, out var d, out var enchant);
        if (o != EnchantOutcome.Success) return new(o);
        // clif_parse_enchantwindow_reset repeats the base check without the random option rule
        if (it!.Equip != 0 || it.EquipSwitch != 0 || it.Attribute != 0) return new(EnchantOutcome.NotAllowed);
        if (!enchant!.TargetItemIds.Contains(it.NameId) || it.Refine < enchant.MinimumRefine || it.EnchantGrade < enchant.MinimumEnchantgrade)
            return new(EnchantOutcome.NotAllowed);
        var first = Math.Max(0, d!.Slots);
        var enchanted = false;
        for (var i = first; i < ItemEnchantDb.MaxSlots; i++) if (it.Cards[i] != 0) enchanted = true;
        if (!enchanted) return new(EnchantOutcome.NotAllowed);
        if (p.Character.Zeny < enchant.ResetZeny) return new(EnchantOutcome.NotEnoughZeny);
        if (FindMaterials(p, enchant.ResetMaterials) is not { } materials) return new(EnchantOutcome.NotEnoughItems);
        // rathena pays first and only then returns when the chance is 0 (zeny and materials are lost); kept.
        var chance = enchant.ResetChance;
        var failed = chance == 0 || (chance < 100000 && rnd.Between(0, 100000) > chance);
        var target = it;
        if (!Commit(store, p, () =>
            {
                Pay(p, data, enchant.ResetZeny, materials);
                if (!failed) for (var i = first; i < ItemEnchantDb.MaxSlots; i++) target.Cards[i] = 0;
            }))
        {
            Result(p, false);
            return new(EnchantOutcome.StoreFailed);
        }
        if (chance == 0) return new(EnchantOutcome.Failed); // rathena returns without an answer
        Result(p, !failed);
        return new(failed ? EnchantOutcome.Failed : EnchantOutcome.Success);
    }
}
