// Items lying on the map, picking them up and throwing them down. Ported from
// rathena (commit 1c33058), GPL-3.0: map.cpp map_get_new_object_id 1649-1675,
// map_clearflooritem_timer 1681-1697, map_clearflooritem 1703-1713,
// map_cell_free 1724-1742, map_search_freecell_dist 1757-1779,
// map_addflooritem 2007-2075; pc.cpp pc_dropitem 6137-6181, pc_takeitem
// 6189-6276; party.cpp party_share_loot 1298-1360 (Social/PartyRewards.cs); clif.cpp
// clif_parse_TakeItem 12005-12034, clif_parse_DropItem 12041-12068,
// clif_dropflooritem 864-925 (ZC_ITEM_FALL_ENTRY 0x0add), clif_clearflooritem
// 929-940, clif_getareachar_item 5390-5404 (ZC_ITEM_ENTRY), clif_takeitem 5314,
// clif_additem 2837 fail form, clif_dropitem 2894.
//
// A floor item is a Unit on its MapInstance, so the map's appear/vanish code shows
// it (ZC_ITEM_ENTRY when it comes into sight, ZC_ITEM_DISAPPEAR when it leaves).
// pc_candrop (pc.cpp:11356-11369) checks item_db Trade NoDrop and the group permissions (Data/PlayerGroupDb.cs).
// Left out: item_flooritem_check (the item_noequip map flag list), the drop pillar effect (item_db DropEffect and random
// option pillars are not loaded, so ShowDropEffect is always 0), pet egg data
// deletion on expiry, unit_stop_attack on pickup, and the CLR_DEAD vanish sent when a dead player tries to pick up.
using System.Collections.Concurrent;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>rathena flooritem_data.</summary>
public sealed class FloorItem : Unit
{
    public required InventoryItem Item { get; init; }
    public required ItemData Data { get; init; }
    public int Amount => Item.Amount;
    public int FirstGetCharId { get; init; }
    public int SecondGetCharId { get; init; }
    public int ThirdGetCharId { get; init; }
    public long FirstGetTick { get; init; }
    public long SecondGetTick { get; init; }
    public long ThirdGetTick { get; init; }
    public int MobId { get; init; }
    public byte SubX { get; init; }
    public byte SubY { get; init; }
    public bool ShowDropEffect { get; init; }
    /// <summary>
    /// The item came from a dead monster's loot list (md->lootitems, mob_process_drop_list's loot pass), not from its
    /// drop rolls. rathena keeps no such mark; ro_server sets it so the two can be told apart (tests, the MCP).
    /// </summary>
    public bool Looted { get; internal set; }
    internal TimerHandle? ClearTimer;

    public override string DisplayName => Data.Name;

    /// <summary>ZC_ITEM_FALL_ENTRY when it drops, ZC_ITEM_ENTRY for someone who starts seeing it.</summary>
    public override IPacket AppearPacket(long now, bool spawned) => spawned
        ? new ZcItemFallEntry
        {
            Itaid = (uint)Id, Itid = (uint)Item.NameId, Type = (ushort)Data.ClientType, IsIdentified = (byte)(Item.Identify ? 1 : 0),
            X = (short)X, Y = (short)Y, SubX = SubX, SubY = SubY, Count = (short)Amount,
            ShowDropEffect = 0, DropEffectMode = 0, // DROPEFFECT_NONE; see the header
        }
        : new ZcItemEntry
        {
            Aid = (uint)Id, ItemId = (uint)Item.NameId, Identify = (byte)(Item.Identify ? 1 : 0),
            X = (ushort)X, Y = (ushort)Y, Amount = (ushort)Amount, SubX = SubX, SubY = SubY,
        };
}

public static class FloorItems
{
    public const int MinFloorItem = 2;            // map.hpp:76
    public const int MaxFloorItem = 2_000_000;    // map.hpp:77 START_ACCOUNT_NUM

    /// <summary>pc_additem failure codes as clif_additem sends them; 6 is the generic failure of clif_parse_TakeItem.</summary>
    public const byte PickupFailGeneric = 6;

    private static readonly ConcurrentDictionary<int, byte> _live = new();
    private static readonly object _idLock = new();
    private static int _lastId = MinFloorItem - 1;

    /// <summary>map_get_new_object_id: next free id in [MIN_FLOORITEM, MAX_FLOORITEM), 0 if none.</summary>
    public static int NewObjectId()
    {
        lock (_idLock)
        {
            var i = _lastId + 1;
            while (i != _lastId)
            {
                if (i == MaxFloorItem) i = MinFloorItem;
                if (!_live.ContainsKey(i)) break;
                i++;
            }
            if (i == _lastId) return 0;
            _lastId = i;
            _live[i] = 0;
            return i;
        }
    }

    private static void FreeId(int id) => _live.TryRemove(id, out _);

    private static int RndValue(IBattleRandom rnd, int min, int max) => min + rnd.Next(max - min + 1); // rnd_value

    /// <summary>The block_list type map_count_oncell compares against.</summary>
    public static BlType TypeOf(Unit u) => u switch
    {
        Player => BlType.Pc,
        FloorItem => BlType.Item,
        _ when u.GetType().Name.Contains("Npc", StringComparison.Ordinal) => BlType.Npc,
        _ => BlType.Mob,
    };

    /// <summary>map_cell_free: walkable, not near the edge, and no unit of the given types on it.</summary>
    public static bool CellFree(MapInstance map, int x, int y, BlType type, BattleConfig bc)
    {
        var cells = map.Cells;
        var edge = Math.Min(bc.Get("map_edge_size", 15), 5);
        if (x < edge || x > cells.Width - edge || y < edge || y > cells.Height - edge) return false;
        if (!cells.Walkable(x, y)) return false;
        return !map.UnitsInRange(x, y, 0).Any(u => u.X == x && u.Y == y && (TypeOf(u) & type) != 0);
    }

    /// <summary>map_search_freecell_dist: try each of the 8 directions once, quadrants mirrored at random.</summary>
    public static bool SearchFreeCellDist(MapInstance map, ref int x, ref int y, int distMin, int distMax, BlType type, BattleConfig bc, IBattleRandom rnd)
    {
        var mirrorX = rnd.Next(2) != 0 ? -1 : 1;
        var mirrorY = rnd.Next(2) != 0 ? -1 : 1;
        for (var i = -1; i <= 1; i++)
            for (var j = -1; j <= 1; j++)
            {
                if (i == 0 && j == 0) continue;
                var cx = x + mirrorX * i * RndValue(rnd, distMin, distMax);
                var cy = y + mirrorY * j * RndValue(rnd, distMin, distMax);
                if (CellFree(map, cx, cy, type, bc))
                {
                    x = cx;
                    y = cy;
                    return true;
                }
            }
        return false;
    }

    /// <summary>
    /// map_addflooritem. dir: null = DIR_MAX (a random free cell next to x,y), Dir.Center = DIR_CENTER
    /// (exactly x,y), another direction = the neighbour cell that way (or a free one next to it).
    /// flags: 1 MVP item (longer protection), 2 search 5x5 instead of 3x3, 4 skip the droppable check.
    /// mob: the monster that dropped it; bosses and MVPs give longer loot protection.
    /// Call on the map's actor. Returns null when no cell or id was found.
    /// </summary>
    public static FloorItem? Add(MapInstance map, GameData data, InventoryItem item, int amount, int x, int y,
        int firstCharId, int secondCharId, int thirdCharId, int flags, MobData? mob, bool canShowEffect, Dir? dir,
        BlType type, IBattleRandom? rnd = null)
    {
        rnd ??= SharedBattleRandom.Instance;
        var bc = data.Battle;
        if (data.Items.Get(item.NameId) is not { } d || amount <= 0) return null;

        if (dir is { } dd && dd != Dir.Center)
        {
            x += PathSearchPort.DirX[(int)dd];
            y += PathSearchPort.DirY[(int)dd];
        }
        if (dir is null || (dir != Dir.Center && !CellFree(map, x, y, type, bc)))
        {
            if (!SearchFreeCellDist(map, ref x, ref y, 1, (flags & 2) != 0 ? 2 : 1, type, bc, rnd) && (type & BlType.Item) != 0)
                return null;
        }
        if (!map.Cells.InBounds(x, y)) return null;

        var id = NewObjectId();
        if (id == 0) return null;
        var now = map.Now;
        var extend = (flags & 1) != 0 || (mob is not null && mob.IsBoss);
        long first, second, third;
        if (extend)
        {
            first = now + bc.Get("mvp_item_first_get_time", 10000);
            second = first + bc.Get("mvp_item_second_get_time", 10000);
            third = second + bc.Get("mvp_item_third_get_time", 2000);
        }
        else
        {
            first = now + bc.Get("item_first_get_time", 3000);
            second = first + bc.Get("item_second_get_time", 2000);
            third = second + bc.Get("item_third_get_time", 2000);
        }
        var copy = item.Clone();
        copy.Amount = amount;
        copy.Equip = 0;
        copy.EquipSwitch = 0;
        copy.Index = 0;
        copy.DbId = 0;
        var subX = (byte)(RndValue(rnd, 1, 4) * 3);
        var subY = (byte)(RndValue(rnd, 1, 4) * 3);
        var fitem = new FloorItem
        {
            Id = id, Item = copy, Data = d, X = x, Y = y,
            FirstGetCharId = firstCharId, SecondGetCharId = secondCharId, ThirdGetCharId = thirdCharId,
            FirstGetTick = first, SecondGetTick = second, ThirdGetTick = third,
            MobId = mob?.Id ?? 0, SubX = subX, SubY = subY, ShowDropEffect = canShowEffect,
        };
        fitem.ClearTimer = map.Actor.AddTimer(now + bc.Get("flooritem_lifetime", 60000), _ => Clear(fitem));
        map.Add(fitem, spawned: true); // clif_dropflooritem to the area
        return fitem;
    }

    /// <summary>map_clearflooritem (and the lifetime timer): ZC_ITEM_DISAPPEAR to the area, then gone.</summary>
    public static void Clear(FloorItem fitem)
    {
        fitem.ClearTimer?.Cancel();
        fitem.ClearTimer = null;
        if (fitem.Map is { } map) map.Remove(fitem, VanishType.OutOfSight);
        FreeId(fitem.Id);
    }

    private static ZcItemPickupAck FailAck(byte fail) => new()
    {
        Index = 2, Count = 0, Result = fail, // clif_additem(sd, 0, 0, fail)
        Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(),
    };

    /// <summary>clif_parse_TakeItem: CZ_ITEM_PICKUP2. Sends the failure ack when nothing was picked up.</summary>
    public static bool HandlePickup(Player p, GameData data, int objectId)
    {
        if (p.Character.Hp > 0 && p.Map is { } map && map.Find(objectId) is FloorItem fitem && TakeItem(p, data, fitem))
            return true;
        p.Send(FailAck(PickupFailGeneric)); // the client needs a reply or it stops picking up
        return false;
    }

    /// <summary>pc_takeitem, with the party's shared pickup priority and random loot share.</summary>
    public static bool TakeItem(Player p, GameData data, FloorItem fitem)
    {
        if (fitem.Map is not { } map || p.Map != map) return false;
        if (Math.Max(Math.Abs(fitem.X - p.X), Math.Abs(fitem.Y - p.Y)) > 2) return false; // check_distance_bl(fitem, sd, 2)
        if (p.Sc.CantPickup > 0) return false; // sc.cant.pickup: hidden, cloaked, playing dead, blade stop (pc.cpp:6200)
        if (Status.Manner.Blocks(p, Status.Manner.NoItem)) return false; // sc.cant.pickup: SC_NOCHAT with MANNER_NOITEM (pc.cpp:6200, status.cpp:5747-5762)

        // Wait for the loot priority of the top attackers before you (or before your party, with shared pickup).
        var party = map.Social?.Parties.Of(p);
        var getTick = Social.PartyRewards.ItemGetTick(map.Social?.World, p, fitem, party);
        if (map.Now - getTick < 0) return false;

        // party_share_loot: the item may go to another member of the party.
        var (flag, _) = Social.PartyRewards.ShareLoot(map.Social?.Parties, party, p, fitem.Item, fitem.Amount, fitem.FirstGetCharId, data, map.Random);
        if (flag != AddItemResult.Success)
        {
            p.Send(FailAck((byte)flag));
            return true;
        }
        // clif_takeitem: the pick-up motion
        map.SendArea(p.X, p.Y, new ZcNotifyAct { SrcId = p.Id, TargetId = fitem.Id, Type = (byte)DamageType.PickupItem });
        // a monster's special item (pc.cpp:6260-6264, Items/SpecialItemBroadcast.cs)
        if (fitem.MobId != 0 && data.Items.Get(fitem.Item.NameId) is { } d && SpecialItemBroadcast.Announces(map, p, d))
            SpecialItemBroadcast.MonsterItem(map.World, data, p, d.Id, fitem.MobId);
        Clear(fitem);
        return true;
    }

    /// <summary>clif_parse_DropItem + pc_dropitem (index is the server index; the client sends index + 2).</summary>
    public static bool Drop(Player p, GameData data, int index, int amount, IBattleRandom? rnd = null)
    {
        if (TryDrop(p, data, index, amount, rnd))
        {
            PlayerIdle.Touch(p, PlayerIdle.DropItem, data.Battle); // clif.cpp:12060-12061
            return true;
        }
        p.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = 0 }); // the client does not like being ignored
        return false;
    }

    /// <summary>pc_candrop (pc.cpp:11356-11369); sc.cant.drop is asked in TryDrop.</summary>
    public static bool CanDrop(Player p, InventoryItem it, GameData data)
    {
        if (it.Cards[0] == 0x0100 && it.Attribute == 1) return false; // itemdb_ishatched_egg (CARD0_PET)
        if (p.HasPermission(data.Groups, PcPermission.TradeUnconditional)) return true; // no restriction
        if (!p.CanGiveItems(data.Groups)) return false;
        if (it.ExpireTime is not null || (it.Bound != 0 && !p.CanGiveBoundedItems(data.Groups))) return false;
        return ItemViews.Allowed(it, data.Items, ItemTrade.NoDrop, data.Groups.Level(p.GroupId)); // itemdb_isdropable
    }

    private static bool TryDrop(Player p, GameData data, int index, int amount, IBattleRandom? rnd)
    {
        if (p.Character.Hp <= 0 || p.Map is not { } map || !p.OnMap) return false;
        if (NpcClick.CantAct2(p) || map.World?.NpcScripts?.IsBusy(p.CharId) == true) return false; // pc_cant_act2(sd) || sd->npc_id (clif.cpp:12051)
        if (p.Sc.CantDrop > 0) return false; // sc.cant.drop: auto counter, blade stop (clif.cpp:12054)
        if (Status.Manner.Blocks(p, Status.Manner.NoItem)) return false; // sc.cant.drop: SC_NOCHAT with MANNER_NOITEM (clif.cpp:12054, status.cpp:5765-5780)
        if (index < 0 || index >= InventoryOps.MaxInventory || amount <= 0) return false;
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId == 0 || it.Amount <= 0 || it.Amount < amount || data.Items.Get(it.NameId) is null) return false;
        if (Trade.IsTrading(p) || Vending.IsOpen(p)) return false; // sd->state.trading || sd->state.vending
        if (it.EquipSwitch != 0) return false;
        if (!CanDrop(p, it, data))
        {
            Cart.Display(p, "This item cannot be dropped."); // msg_txt 263
            return false;
        }
        var type = data.Battle.Get("item_stacking", 1) != 0 ? 0 : BlType.Item; // BL_NUL : BL_ITEM
        if (Add(map, data, it, amount, p.X, p.Y, 0, 0, 0, 2 | 4, null, false, null, type, rnd) is null) return false;
        InventoryOps.Delete(p, data, index, amount, reason: 0, notify: false);
        p.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = (ushort)amount });
        return true;
    }
}
