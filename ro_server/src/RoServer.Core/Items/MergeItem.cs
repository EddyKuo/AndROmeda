// Item merging (mergeitem): stacks of the same stackable item that carry a unique id (Flags.UniqueId items are kept
// apart in the inventory) are joined into one.
// Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0: clif_merge_item_ack 21143-21159,
// clif_merge_item_has_pair 21166-21177, clif_merge_item_check 21185-21198, clif_merge_item_open 21205-21234,
// clif_parse_merge_item_req 21244-21329, clif_parse_merge_item_cancel 21336-21338; BUILDIN_FUNC(mergeitem)
// script.cpp:24112-24120; item_data::isStackable itemdb.cpp:4932-4942.
// Difference on purpose: the main index sent again among the others is ignored (rathena adds it to the set, counts
// its amount twice and clears its slot).
// Left out: log_pick_pc (LOG_TYPE_MERGE_ITEM).
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>enum MERGE_ITEM_ACK (clif.hpp:135-139).</summary>
public enum MergeItemAck : byte { Success = 0, FailedNotMerge = 1, FailedMaxCount = 2 }

public static class MergeItem
{
    /// <summary>MSI_NOT_EXIST_MERGE_ITEM for PACKETVER 20260219 (clif.hpp:631).</summary>
    public const ushort MsiNotExistMergeItem = 2183;

    /// <summary>CARD0_FORGE, CARD0_CREATE, CARD0_PET (itemdb.hpp:33-35): itemdb_isspecial.</summary>
    private static bool IsSpecial(int card0) => card0 is 0x00FF or 0x00FE or 0x0100;

    /// <summary>item_data::isStackable.</summary>
    private static bool IsStackable(ItemData d) =>
        d.Type is not (ItemType.Weapon or ItemType.Armor or ItemType.PetEgg or ItemType.PetArmor or ItemType.ShadowGear);

    /// <summary>clif_merge_item_check.</summary>
    private static bool Check(ItemData? d, InventoryItem? it) =>
        d is not null && it is not null && d.Type != ItemType.Cash && IsStackable(d)
        && !(it.Cards.Length > 0 && IsSpecial(it.Cards[0])) && it.UniqueId != 0;

    /// <summary>clif_merge_item_has_pair: another stack of the same item with the same bind.</summary>
    private static bool HasPair(Player sd, InventoryItem it) =>
        sd.Inventory.Any(o => o != it && o.NameId == it.NameId && o.Bound == it.Bound);

    /// <summary>clif_merge_item_open: the indexes that can be merged, or MSI_NOT_EXIST_MERGE_ITEM for fewer than two.</summary>
    public static int Open(Player sd, GameData data)
    {
        var pkt = new ZcMergeItemOpen();
        foreach (var it in sd.Inventory.OrderBy(i => i.Index))
        {
            if (!Check(data.Items.Get(it.NameId), it)) continue;
            if (HasPair(sd, it)) pkt.Items.Add(new ZcItemidentifyListSub { Index = (ushort)(it.Index + 2) });
        }
        if (pkt.Items.Count < 2) // No item need to be merged
        {
            sd.Send(new ZcMsg { MsgId = MsiNotExistMergeItem });
            return 0;
        }
        sd.Send(pkt);
        return pkt.Items.Count;
    }

    private static void Ack(Player sd, MergeItemAck type, int index = 0, int count = 0) =>
        sd.Send(new ZcAckMergeItem { Index = (short)(type == MergeItemAck.Success ? index + 2 : index), Amount = (short)count, Reason = (byte)type });

    /// <summary>clif_parse_merge_item_req with client indexes. True when the stacks were merged.</summary>
    public static bool Merge(Player sd, GameData data, IReadOnlyList<int> clientIndexes)
    {
        if (clientIndexes.Count < 2) // No item need to be merged
        {
            sd.Send(new ZcMsg { MsgId = MsiNotExistMergeItem });
            return false;
        }
        var idxMain = (ushort)(clientIndexes[0] - 2);
        if (idxMain >= InventoryOps.MaxInventory) return false;
        var main = sd.Inventory.FirstOrDefault(i => i.Index == idxMain);
        var mainData = main is null ? null : data.Items.Get(main.NameId);
        if (!Check(mainData, main))
        {
            sd.Send(new ZcMsg { MsgId = MsiNotExistMergeItem });
            return false;
        }
        // Ensure each index only comes once
        var others = new List<InventoryItem>();
        for (var i = 1; i < clientIndexes.Count; i++)
        {
            var idx = (ushort)(clientIndexes[i] - 2);
            if (idx >= InventoryOps.MaxInventory) return false;
            if (sd.Inventory.FirstOrDefault(it => it.Index == idx) is not { } other || data.Items.Get(other.NameId) is not { } d) return false;
            if (d.Id != mainData!.Id) return false; // Check if it is the same item
            if (!Check(d, other))
            {
                sd.Send(new ZcMsg { MsgId = MsiNotExistMergeItem });
                return false;
            }
            if (!others.Contains(other)) others.Add(other);
        }
        others.Remove(main!); // the main slot itself is not merged into itself (unordered_set of the others)
        if (others.Count == 0)
        {
            sd.Send(new ZcMsg { MsgId = MsiNotExistMergeItem });
            return false;
        }
        long total = main!.Amount + others.Sum(o => (long)o.Amount);
        var stack = mainData!.StackAmount;
        if (stack == 0) stack = InventoryOps.MaxAmount;
        if (total >= stack)
        {
            Ack(sd, MergeItemAck.FailedMaxCount);
            return false;
        }
        // Merrrrge!!!!
        foreach (var o in others.OrderBy(o => o.Index))
        {
            var amount = o.Amount;
            sd.Inventory.Remove(o);
            sd.Send(new ZcDeleteItemFromBody { DeleteType = 0, Index = (ushort)(o.Index + 2), Count = (short)amount }); // clif_delitem
        }
        main.Amount = (int)total;
        Ack(sd, MergeItemAck.Success, main.Index, (int)total);
        return true;
    }
}
