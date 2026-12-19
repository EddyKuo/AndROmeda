// Giving an item group to a player, moved out of Data/ItemGroupDb.cs so Data does not depend on Items, Units or
// World. Ported from rathena src/map/itemdb.cpp (commit 1c33058), GPL-3.0: pc_get_itemgroup_sub 3046-3114,
// pc_get_itemgroup 3122-3145; an Announced entry is told to everyone (Items/SpecialItemBroadcast.cs). Used by Laphine synthesis rewards (clif_parse_laphine_synthesis -> pc_get_itemgroup)
// and the getgroupitem script command.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Items;

public static class ItemGroupGiving
{
    private const int MaxEnchantGrade = 4; // ENCHANTGRADE_A, status.hpp e_enchantgrade

    /// <summary>pc_get_itemgroup: false for an unknown group (rathena returns 2).</summary>
    public static bool GiveGroup(this ItemGroupDb db, int groupId, bool identify, Player p, GameData data, IRandom rnd)
    {
        if (db.Get(groupId) is not { } group) return false;
        foreach (var random in group.SubGroups.Values)
            switch (random.Algorithm)
            {
                case GroupAlgorithm.Random:
                case GroupAlgorithm.SharedPool:
                    GiveSub(p, data, rnd, identify, ItemGroupDb.RandomEntry(random, rnd));
                    break;
                case GroupAlgorithm.All:
                    foreach (var e in random.Data.Values) GiveSub(p, data, rnd, identify, e);
                    break;
            }
        return true;
    }

    /// <summary>pc_get_itemgroup_sub.</summary>
    private static void GiveSub(Player p, GameData data, IRandom rnd, bool identify, ItemGroupEntry? e)
    {
        if (e is null || data.Items.Get(e.NameId) is not { } d) return;
        var tmp = new InventoryItem { NameId = e.NameId, Bound = (byte)e.Bound, Identify = identify || d.Type is not (ItemType.Weapon or ItemType.Armor or ItemType.PetArmor or ItemType.ShadowGear) };
        var getAmount = InventoryOps.IsStackable(d) && e.Stacked ? e.Amount : 1;
        for (var i = 0; i < e.Amount; i += getAmount)
        {
            var item = tmp.Clone();
            if (d.IsEquip)
            {
                item.Refine = (byte)(e.RefineMinimum > 0 && e.RefineMaximum > 0 ? Between(rnd, e.RefineMinimum, e.RefineMaximum)
                    : e.RefineMinimum > 0 ? Between(rnd, e.RefineMinimum, MaxRefine)
                    : e.RefineMaximum > 0 ? Between(rnd, 1, e.RefineMaximum) : 0);
                item.EnchantGrade = (byte)(e.GradeMinimum > 0 && e.GradeMaximum > 0 ? Between(rnd, e.GradeMinimum, e.GradeMaximum)
                    : e.GradeMinimum > 0 ? Between(rnd, e.GradeMinimum, MaxEnchantGrade)
                    : e.GradeMaximum > 0 ? Between(rnd, 0, e.GradeMaximum) : 0);
                e.RandomOptionGroup?.Apply(item, rnd);
            }
            var flag = InventoryOps.Add(p, data, item, getAmount);
            if (flag == AddItemResult.Success)
            {
                // itemdb.cpp:3104-3106: isAnnounced -> intif_broadcast_obtain_special_item(sd, nameid, sd->itemid, BOXITEM)
                if (e.Announced) SpecialItemBroadcast.BoxItem(p.Map?.World, data, p, e.NameId, p.SkillState.ItemId);
            }
            else p.Send(InventoryOps.PickupAck(item, d, 0, (byte)flag)); // clif_additem(sd, 0, 0, flag)
        }
    }

    private static int Between(IRandom rnd, int a, int b) => a > b ? rnd.Between(b, a) : rnd.Between(a, b);
}
