// Item, shop, save point, NPC unload and skill-use rules of script commands. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp isequipped 16777-16852, getequipcardid, getiteminfo (ITEMINFO_* of script.hpp:2238-2258),
//    npcshopupdate, npcshopdelitem, callshop (shop, marketshop, cashshop and barter parts), savepoint, unloadnpc, movenpc,
//    unitskilluseid / unitskillusepos
//  - src/map/npc.cpp npc_movenpc
//  - src/map/itemdb.cpp the SubType constants (W_*, AMMO_*, CARD_*) of the item_db reader 155-200
//  - src/map/mob.cpp:6800-6913 item_data maxchance (the largest adjusted drop rate; MVP rewards count rate/10+1),
//    src/map/npc.cpp:4163-4164 (an item sold in an NPC shop with no drop has maxchance -1)
//  - src/map/npc.cpp npc_buysellsel 2386-2420, npc_unload_duplicates, npc_unload
//
// Left out: view_id (item_db AliasName is not loaded, always 0); maxchance skips no treasure chests (RaceGroups are
// not loaded); item and point shops are not placed, so callshop never opens them; unitskilluseid / unitskillusepos ignore ignore_range and the
// monster chat message (mob_chat_display_message is not ported).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static partial class ScriptUnits
{
    /// <summary>
    /// isequipped: 1 when every item (or card, counted once per slot through sd->bonus.setitem_hash) is worn, 0 when
    /// one is not (the hashes are put back), -1 without a positive id.
    /// </summary>
    public static int IsEquipped(Player sd, GameData data, IReadOnlyList<int> ids)
    {
        var bonus = StatusCalcPort.BonusOf(sd);
        // Original hash to reverse it when full check fails.
        uint setitemHash = bonus.SetItemHash, setitemHash2 = bonus.SetItemHash2;
        var index = EquipSlots.Index(sd);
        var ret = -1;
        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            if (id <= 0) continue;
            var flag = 0;
            for (var j = 0; j < EquipSlots.Max; j++)
            {
                var it = index[j];
                if (it is null) continue;
                if (EquipSlots.IsSame(i, index, it)) continue; // rathena passes the argument counter i here, not j
                if (data.Items.Get(it.NameId) is null) continue;
                if (data.Items.Get(id) is not { Type: ItemType.Card })
                {
                    if (it.NameId != id) continue;
                    flag = 1;
                    break;
                }
                // Cards
                if (IsSpecial(it.Cards[0])) continue;
                for (var k = 0; k < it.Cards.Length; k++)
                {
                    // New hash system which should support up to 4 slots on any equipment. [Skotlex]
                    if (it.Cards[k] != id) continue;
                    var hash = 1u << ((j < 5 ? j : j - 5) * 4 + k);
                    // check if card is already used by another set
                    if (((j < 5 ? bonus.SetItemHash : bonus.SetItemHash2) & hash) != 0) continue;
                    // We have found a match
                    flag = 1;
                    // Set hash so this card cannot be used by another
                    if (j < 5) bonus.SetItemHash |= hash;
                    else bonus.SetItemHash2 |= hash;
                    break;
                }
                if (flag != 0) break; // Card found
            }
            ret = ret == -1 ? flag : ret & flag;
            if (ret == 0) break;
        }
        if (ret == 0)
        {
            // When check fails, restore original hash values. [Skotlex]
            bonus.SetItemHash = setitemHash;
            bonus.SetItemHash2 = setitemHash2;
        }
        return ret;
    }

    /// <summary>getequipcardid: the card in slot (0..3) of the item worn at EQI slot num; 0 when none.</summary>
    public static int EquipCard(Player sd, int num, int slot)
    {
        InventoryItem? it = null;
        if (num >= 0 && num < EquipSlots.Max) it = sd.EquippedAt(EquipSlots.Bitmask[num]); // equip_index_check + pc_checkequip
        return it is not null && slot >= 0 && slot < 4 ? it.Cards[slot] : 0;
    }

    private static readonly string[] AmmoTypes = ["", "Arrow", "Dagger", "Bullet", "Shell", "Grenade", "Shuriken", "Kunai", "Cannonball", "ThrowWeapon"];
    private static readonly string[] CardTypes = ["Normal", "Enchant"];

    /// <summary>item->subtype: W_* for weapons, AMMO_* for ammunition, CARD_* for cards, else 0.</summary>
    public static int SubType(ItemData d, GameData data)
    {
        var s = d.SubType;
        if (s is null) return 0;
        static int Find(string[] names, string s) => Array.FindIndex(names, n => n.Length > 0 && string.Equals(n, s, StringComparison.OrdinalIgnoreCase));
        return d.Type switch
        {
            ItemType.Weapon => data.Status.WeaponTypes.TryGetValue("W_" + s, out var w) ? w : 0,
            ItemType.Ammo => Math.Max(Find(AmmoTypes, s), 0),
            ItemType.Card => Math.Max(Find(CardTypes, s), 0),
            _ => 0,
        };
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, Dictionary<int, int>> MaxChances = new();

    /// <summary>item_data maxchance: 0 when nothing drops it, -1 when only NPC shops sell it.</summary>
    public static int MaxChance(GameWorld world, int itemId)
    {
        var table = MaxChances.GetValue(world, w =>
        {
            var t = new Dictionary<int, int>();
            void Raise(int id, int rate)
            {
                if (!t.TryGetValue(id, out var cur) || cur == -1 || cur < rate) t[id] = rate; // item has bigger drop chance or sold in shops
            }
            var bc = w.Data.Battle;
            foreach (var mob in w.Data.Mobs.All)
            {
                foreach (var drop in mob.MvpDrops)
                {
                    var rate = MobRewards.AdjustedMvpDropRate(drop, bc);
                    if (rate != 0 && w.Data.Items.Get(drop.ItemId) is not null) Raise(drop.ItemId, rate / 10 + 1); // reduce MVP drop info to not spoil common drop rate
                }
                foreach (var drop in mob.Drops)
                {
                    if (w.Data.Items.Get(drop.ItemId) is not { } item) continue;
                    var rate = MobRewards.AdjustedDropRate(mob, drop, item, bc);
                    if (rate != 0) Raise(drop.ItemId, rate);
                }
            }
            foreach (var nd in w.Npcs.All)
                foreach (var si in nd.Shop)
                    if (t.GetValueOrDefault(si.ItemId) == 0) t[si.ItemId] = -1; // -1 would show that the item's sold in NPC Shop
            return t;
        });
        lock (table) return table.GetValueOrDefault(itemId);
    }

    /// <summary>
    /// npcshopupdate (script.cpp:24237-24262): price 0 keeps it, below 0 takes item_db's buy price (refused for cash,
    /// point and item shops); a marketshop also takes the stock and writes the row (npc_market_tosql). False for a
    /// bad price or item.
    /// </summary>
    public static bool ShopUpdate(Npc nd, GameData data, int itemId, int price, int stock = -1, World.GameWorld? world = null)
    {
        lock (nd) return ShopUpdateLocked(nd, data, itemId, price, stock, world); // Economy/NpcShops.cs buys under the same lock
    }

    private static bool ShopUpdateLocked(Npc nd, GameData data, int itemId, int price, int stock, World.GameWorld? world)
    {
        for (var i = 0; i < nd.Shop.Count; i++)
        {
            if (nd.Shop[i].ItemId != itemId) continue;
            var value = nd.Shop[i].Price;
            if (price != 0)
            {
                value = price;
                if (price < 0)
                {
                    if (nd.Spawn.ShopType is NpcShopType.CashShop or NpcShopType.PointShop or NpcShopType.ItemShop) return false; // Invalid price in shop
                    if (data.Items.Get(itemId) is not { } id) return false; // Item ID does not exist
                    value = id.Buy;
                }
            }
            var market = nd.Spawn.ShopType == NpcShopType.MarketShop;
            nd.SetShopPrice(i, value, market ? stock : null);
            if (market && world is not null) Economy.NpcMarket.ToSql(world, nd, nd.Shop[i]);
        }
        return true;
    }

    /// <summary>
    /// callshop: on an NPCTYPE_SHOP flag 1 the buy window, 2 the sell window, else the buy/sell menu; a marketshop opens
    /// the market window (false when nothing is in stock), a cashshop the cash point list (script.cpp:18172-18237).
    /// </summary>
    public static bool CallShop(MapInstance map, Player sd, Npc nd, int flag)
    {
        if (nd.Subtype == NpcSubtype.Barter)
        {
            // sd->state.callshop is set by the callshop adapter; then sd->npc_shopid (script.cpp:18222-18235)
            if (map.Data is { } data) Economy.NpcBarter.Open(sd, nd, data);
            NpcPlayerState.Of(sd).ShopId = nd.Id;
            return true;
        }
        if (nd.Spawn.ShopType == NpcShopType.MarketShop) return Economy.NpcShops.OpenMarket(map, sd, nd);
        if (nd.Spawn.ShopType != NpcShopType.Shop)
        {
            Economy.NpcShops.ShowCashShop(map.World, sd, nd);
            return true;
        }
        switch (flag)
        {
            case 1:
            case 2:
                // npc_buysellsel
                if (!NpcClick.CheckNear(sd, nd)) break;
                NpcPlayerState.Of(sd).ShopId = nd.Id;
                if (flag == 1) sd.Send(NpcShop.BuyList(sd, nd, map.Data!));
                else sd.Send(NpcShop.SellList(sd, map.Data!));
                break;
            default:
                sd.Send(new ZcSelectDealtype { NpcId = (uint)nd.Id }); // clif_npcbuysell
                break;
        }
        NpcPlayerState.Of(sd).ShopId = nd.Id; // sd->npc_shopid = nd->id
        return true;
    }

    /// <summary>savepoint: an area (dx, dy &gt;= 0) picks one of 10 random cells; false when the cell is not walkable.</summary>
    public static bool SavePoint(GameWorld world, Player sd, string mapName, int x, int y, int dx, int dy, IRandom rnd)
    {
        var cells = world.Cells(mapName);
        if (dx >= 0 && dy >= 0)
        {
            int x1 = x + dx, y1 = y + dy, x0 = x - dx, y0 = y - dy;
            var n = 10;
            do
            {
                x = rnd.Between(x0, x1);
                y = rnd.Between(y0, y1);
            } while (cells is not null && (--n) > 0 && !cells.Walkable(x, y));
        }
        // Check for valid coordinates if map in local map-server
        if (cells is not null && !cells.Walkable(x, y)) return false;
        sd.Character.SaveMap = GameWorld.MapName(mapName); // pc_setsavepoint
        sd.Character.SaveX = (short)x;
        sd.Character.SaveY = (short)y;
        return true;
    }

    /// <summary>
    /// npc_unload_duplicates + npc_unload: the NPC and the duplicates made from it leave the world. Their ids.
    /// map_foreachnpc walks id_db (map.cpp:2542-2564), an int DBMap: bucket id % HASH_SIZE, then by id inside the bucket
    /// (db.cpp:112, 997-1002, the iterator walks the buckets in turn); the order decides npc_remove_map's swaps.
    /// The script side forgets each one too (npc_unload_ev, then npc_read_event_script: its OnTimer, player timers and
    /// event labels stop), for every caller: the unloadnpc command, a GM's /kick on the NPC, a plugin (R6-7).
    /// </summary>
    public static List<int> UnloadNpc(GameWorld world, Npc nd)
    {
        const int HashSize = 256 + 27; // HASH_SIZE (db.cpp:112)
        var gone = world.Npcs.All.Where(d => d != nd && d.Spawn.SourceExName == nd.ExName)
            .OrderBy(d => (uint)d.Id % HashSize).ThenBy(d => d.Id).ToList();
        gone.Add(nd);
        foreach (var d in gone)
        {
            world.UnloadNpc(d);
            world.NpcScripts?.Unloaded(d.Id);
        }
        return gone.Select(d => d.Id).ToList();
    }

    /// <summary>NPC_NAME_LENGTH (mmo.hpp:157).</summary>
    public const int NpcNameLength = 50;

    // Ported from rathena src/map/npc.cpp:5847-5885 npc_duplicate_npc and 4524-4677 npc_parse_duplicate (commit 1c33058), GPL-3.0
    /// <summary>
    /// npc_duplicate_npc: the copy gets the exname "&lt;i&gt;_&lt;map id&gt;_&lt;x&gt;_&lt;y&gt;" (the first i not in use) and the
    /// source's script, shop or warp, as npc_parse_duplicate reads the "name::exname" and "class{,xs,ys}" words it is
    /// given. With an owner (duplicate_dynamic) the copy is that character's dynamic NPC (npc.cpp:4591-4594). Null when
    /// npc_parse_duplicate skips the line.
    /// </summary>
    public static Npc? DuplicateNpc(GameWorld world, Npc dnd, GameApi.NpcDuplicateSpec spec, int mapId, Player? owner = null)
    {
        var map = world.Cells(spec.Map)!.Name;
        var name = spec.Name is { } n ? System.Text.Encoding.Latin1.GetBytes(n) : dnd.Name; // nd->name
        var class_ = spec.Class ?? dnd.Class; // nd->class_
        var dir = spec.Dir ?? (int)dnd.Dir; // nd->ud.dir
        // nd->u.scr.xs / ys (the union's script fields: a warp source reads other fields there, left as its span)
        var xs = spec.Xs ?? dnd.Spawn.TouchXs;
        var ys = spec.Ys ?? dnd.Spawn.TouchYs;
        // Making sure the generated name is not used for another npc.
        var i = 0;
        string exname;
        do exname = Trunc($"{i++}_{mapId}_{spec.X}_{spec.Y}"); while (world.Npcs.ByExName(exname) is not null);
        // w4: "class,xs,ys" with a touch area, else "class"
        var w4 = xs >= 0 && ys >= 0 ? new[] { class_, xs, ys } : [class_];
        // npc_parse_duplicate: a warp reads "%hd,%hd" (its span: the class and xs words), a script "%*[^,],%hd,%hd"
        int sxs = -1, sys = -1;
        if (dnd.Subtype == NpcSubtype.Warp)
        {
            if (w4.Length < 2) return null; // "Invalid span format for duplicate warp"
            (sxs, sys) = (w4[0], w4[1]);
        }
        else if (dnd.Subtype == NpcSubtype.Script && w4.Length == 3) (sxs, sys) = (w4[1], w4[2]);
        var warpDebug = world.Data.Battle.Get("warp_point_debug", 0) != 0;
        var spawn = dnd.Spawn with
        {
            Map = map, X = spec.X, Y = spec.Y, Dir = dir, Name = name, ExName = exname,
            // npc_parseview(w4); a warp is JT_WARPNPC (JT_GUILD_FLAG with warp_point_debug)
            Class = dnd.Subtype == NpcSubtype.Warp ? (warpDebug ? 722 : Npc.WarpClass) : class_,
            TouchXs = dnd.Subtype is NpcSubtype.Warp or NpcSubtype.Script ? sxs : -1,
            TouchYs = dnd.Subtype is NpcSubtype.Warp or NpcSubtype.Script ? sys : -1,
            Shop = dnd.Shop, // the shop's items (nd->u.shop.shop_item)
            SourceExName = dnd.Spawn.SourceExName ?? dnd.ExName, // src_id = dnd->src_id ? dnd->src_id : dnd->id
            Source = "DUPLICATE",
        };
        var nd = new Npc(spawn, world.NewUnitId())
        {
            // copy the original npc state (npc_enable_target with dnd->state)
            IsInvisible = dnd.IsInvisible,
            Option = dnd.Option,
            OwnerCharId = owner?.CharId ?? 0, // nd->dynamicnpc.owner_char_id = owner->status.char_id
        };
        if (owner is not null) world.AddDynamicNpc(owner.CharId, nd.Id); // owner->npc_id_dynamic.push_back(nd->id)
        world.Npcs.Add(nd); // strdb_put(npcname_db, nd->exname, nd)
        if (world.LoadedMap(map) is { } m) // map_addnpc + map_addblock + clif_spawn
        {
            if (m.Actor.IsCurrent) m.PlaceNpc(nd);
            else m.Actor.Post(() => m.PlaceNpc(nd));
        }
        return nd;

        static string Trunc(string s) => s.Length > NpcNameLength ? s[..NpcNameLength] : s;
    }

    /// <summary>unitskilluseid: the unit casts on the target; casttime is seconds added to skill_castfix.</summary>
    public static bool SkillUseId(MapInstance map, Unit bl, GameData data, int skillId, int lv, int targetId, int casttimeSec, int cancel)
    {
        if (bl is Npc nd) CalcNpc(nd, data); // status_calc_npc
        var s = data.Skills.Get(skillId)!;
        var castcancel = cancel >= 0 ? cancel > 0 : s.CastCancel;
        return Skills.UnitSkill.UseId(map, bl, targetId, skillId, lv, casttimeSec * 1000 + Skills.UnitSkill.CastFix(data, s, lv), castcancel);
    }

    /// <summary>unitskillusepos: the unit casts on the cell.</summary>
    public static bool SkillUsePos(MapInstance map, Unit bl, GameData data, int skillId, int lv, int x, int y, int casttimeSec, int cancel)
    {
        if (bl is Npc nd) CalcNpc(nd, data);
        var s = data.Skills.Get(skillId)!;
        var castcancel = cancel >= 0 ? cancel > 0 : s.CastCancel;
        return Skills.UnitSkill.UsePos(map, bl, x, y, skillId, lv, casttimeSec * 1000 + Skills.UnitSkill.CastFix(data, s, lv), castcancel);
    }

    /// <summary>npcshopdelitem: each listed item leaves the shop (the first entry of that id).</summary>
    public static void ShopDelete(Npc nd, IReadOnlyList<int> itemIds, World.GameWorld? world = null)
    {
        var list = nd.Shop.ToList();
        foreach (var id in itemIds)
        {
            var n = list.FindIndex(i => i.ItemId == id);
            if (n >= 0) list.RemoveAt(n);
            // npcshopdelitem (script.cpp:18416-18417): a marketshop also deletes the row
            if (n >= 0 && world is not null && nd.Spawn.ShopType == NpcShopType.MarketShop) Economy.NpcMarket.DelFromSql(world, nd.ExName, id);
        }
        nd.SetShop(list);
    }

    /// <summary>
    /// movenpc: npc_movenpc (out of sight, map_moveblock, in sight) with the cell capped to the map; an NPC whose map is
    /// not loaded yet takes the new cell when the map loads, and if the cell is in another map block it goes to the head
    /// of that block then, after the NPCs that did not move (map_moveblock at the time of the move, map.cpp:518-565).
    /// dir -1 keeps the direction.
    /// </summary>
    public static void MoveNpc(MapInstance? map, Npc nd, int x, int y, int dir)
    {
        if (dir >= 0) nd.Dir = (Dir)(dir % 8);
        if (map is null || nd.Map != map)
        {
            if (nd.Map is null && (x / Unit.BlockSize != nd.X / Unit.BlockSize || y / Unit.BlockSize != nd.Y / Unit.BlockSize))
                nd.UnloadedBlockMove = Npc.NextBlockEvent();
            nd.X = x;
            nd.Y = y;
            return;
        }
        x = Math.Clamp(x, 0, map.Cells.Width - 1);
        y = Math.Clamp(y, 0, map.Cells.Height - 1);
        var shown = map.Find(nd.Id) == nd;
        if (shown) map.SendArea(nd.X, nd.Y, new ZcNotifyVanish { Gid = (uint)nd.Id, Type = (byte)VanishType.OutOfSight }, nd); // clif_outsight
        if (shown) map.MoveBlock(nd, x, y);
        else { nd.X = x; nd.Y = y; }
        if (shown && nd is { Visible: true, IsInvisible: false }) map.SendArea(nd.X, nd.Y, nd.AppearPacket(map.Now, true), nd); // clif_insight
    }
}
