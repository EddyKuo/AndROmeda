// Player rules of script commands (batch 6). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp BUILDIN_FUNC(consumeitem) 23351-23411
//  - src/map/script.cpp checkoption 10526-10539, checkcart 10623-10635, checkfalcon 10668-10680, checkriding 10708-10720,
//    checkwug 10746-10758, checkmadogear 10765-10777, checkdragon 22803-22813, ismounting 22857-22867, with the
//    pc_is* macros of src/map/pc.hpp:1181-1212 (NEW_CARTS: pc_iscarton is SC_PUSH_CART) and e_option of
//    src/map/status.hpp:3023-3063
//  - src/map/script.cpp BUILDIN_FUNC(setunittitle) 19944-19964 with clif_name (clif.cpp:9927-10094: ud->title goes in
//    ZC_ACK_REQNAMEALL_NPC), BUILDIN_FUNC(unitwarp) 20075-20101 with unit_warp (unit.cpp:1427-1520) and
//    map_search_freecell (map.cpp:1798-1868, flag 1: around the given cell, no unit)
//  - src/map/pc.cpp pc_setoption 11179-11253 (NEW_CARTS: no cart part), pc_setfalcon 11308-11316, pc_setriding 11321-11332,
//    pc_setmadogear 11340-11351 and
//    src/map/script.cpp setfalcon 10687-10701, setriding 10727-10740, setmadogear 10785-10808, setdragon 22824-22852
//  - src/map/script.cpp getequiprefinecost 26037-26095 (refine_db.findLevelInfo: Data/RefineDb.cs Next), nude 15715-15734,
//    delequip 9885-9911, classchange 15163-15195 with clif_class_change (clif.cpp:1470-1493)
//  - src/map/script.cpp readbook 20929-20942 with clif_readbook (clif.cpp:18404-18411), open_quest_ui 27055-27078 with
//    clif_ui_open (clif.cpp:21965-21991), unitstopwalk 20183-20206, getexp2 24713-24736 with pc_lostexp (pc.cpp)
//  - src/map/script.cpp checkcell 20614-20624 with map_getcellp (map.cpp:3322-3393; CELL_NOSTACK is off), and
//    getbaseexp_ratio 27101-27146 with JobDatabase::get_baseExp (pc.cpp:8629-8633)
//  - src/map/script.cpp BUILDIN_FUNC(getitem2) (getitem2 / getitembound2), BUILDIN_FUNC(rentitem) and
//    BUILDIN_FUNC(rentitem2): the item type rules, pet_create_egg and pc_additem with clif_additem on failure
//
// Left out: consumeitem does not detach and re-attach the calling script (the item script runs in its own VM here, so
// the NPC script keeps its player either way). unitwarp moves a monster or NPC only on its own map (taking a unit to
// another map's actor is not done yet: Unavailable), does not clear its skill units (clear_unit_onwarp), keep or warp
// its slaves (mob_warpslave) or run skill_unit_move; a player leaves with CLR_TELEPORT (WarpAsync), not CLR_OUTSIGHT.
// Rental items get their timer through pc_additem (Items/Rentals.cs); getitem3/4 and rentitem3/4 (random option arrays)
// are not here.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static partial class ScriptUnits
{
    /// <summary>
    /// consumeitem: run_script(item_data->script, 0, sd->id, 0) with sd->itemid set to the item for the run and put back
    /// after it (needed for announcements of group containers). An item without a script does nothing.
    /// </summary>
    public static void ConsumeItem(Player sd, GameData data, ItemData item)
    {
        var previousItemId = sd.SkillState.ItemId; // Save the old item id, if this command was called inside another item
        sd.SkillState.ItemId = item.Id;
        try
        {
            if (data.Status.Scripts is { } runner && !string.IsNullOrWhiteSpace(item.Script))
                runner.Run(new ItemScriptCall(sd, item, ItemScriptKind.Use));
        }
        finally { sd.SkillState.ItemId = previousItemId; } // Restore the old item id
    }

    /// <summary>
    /// sd->sc.option (OPTION_*), whether pc_iscarton (NEW_CARTS: SC_PUSH_CART, kept as CartState here) and whether
    /// SC_ALL_RIDING is on (ismounting).
    /// </summary>
    public static (int Option, bool Cart, bool Mounting) Options(Player sd, GameData data)
    {
        var allRiding = data.StatusChanges.IdOf("SC_ALL_RIDING");
        return (sd.Character.Option, CartState.Of(sd).On, allRiding >= 0 && sd.Sc.Has(allRiding));
    }

    /// <summary>setunittitle: safestrncpy(ud->title, title, NAME_LENGTH), then clif_name_area.</summary>
    public static void SetUnitTitle(GameWorld world, Unit bl, byte[] title)
    {
        bl.Title = title.Length > NameLength - 1 ? title[..(NameLength - 1)] : title;
        if (bl.Map is { } map) NameArea(world, map, bl);
    }

    private const int NameLength = 24;

    /// <summary>clif_name_area: the unit's name packet (clif_name) to the area.</summary>
    private static void NameArea(GameWorld world, MapInstance map, Unit bl)
    {
        switch (bl)
        {
            case Player sd: map.SendArea(sd.X, sd.Y, world.Social.Parties.NamePacket(sd)); break;
            case Mob md: MobName.SendArea(map, md); break;
            case Companion c: map.SendArea(c.X, c.Y, c.NamePacket()); break;
            default:
                var name = System.Text.Encoding.Latin1.GetBytes(bl.DisplayName);
                map.SendArea(bl.X, bl.Y, new ZcAckReqnameallNpc
                {
                    Gid = bl.Id, GroupId = bl.UnitGroupId, UnitName = name.Length > NameLength - 1 ? name[..(NameLength - 1)] : name, Title = bl.Title,
                }, bl as Npc);
                break;
        }
    }

    /// <summary>map_search_freecell(nullptr, m, x, y, rx, ry, 1, 50) on the map's cells (CELL_CHKREACH).</summary>
    public static bool SearchFreeCell(MapCells cells, BattleConfig bc, IRandom rnd, ref int x, ref int y, int rx, int ry, int tries = 50)
    {
        int bx = x, by = y;
        if (rx == 0 && ry == 0) return cells.Walkable(x, y); // No range? Return the target cell then....
        var edge = bc.Get("map_edge_size", 15);
        var edgeValid = Math.Min(edge, 5);
        while (tries-- > 0)
        {
            // For map-wide search, the configured tiles from the edge are not considered (default: 15)
            x = rx >= 0 ? RndValue(rnd, bx - rx, bx + rx) : RndValue(rnd, edge, cells.Width - edge - 1);
            y = ry >= 0 ? RndValue(rnd, by - ry, by + ry) : RndValue(rnd, edge, cells.Height - edge - 1);
            if (x == bx && y == by) continue; // Avoid picking the same target tile.
            // Cells outside the map or within 4-5 cells of the map edge are considered invalid officially
            if (x < edgeValid || x > cells.Width - edgeValid || y < edgeValid || y > cells.Height - edgeValid) continue;
            if (cells.Walkable(x, y)) return true;
        }
        x = bx;
        y = by;
        return false;
    }

    private static int RndValue(IRandom rnd, int min, int max) => max < min ? min : min + rnd.Next(max - min + 1);

    /// <summary>The result of unit_warp's checks: Code is its return value (0 done), X/Y the cell it goes to.</summary>
    public readonly record struct WarpPlan(int Code, int X, int Y);

    /// <summary>
    /// unit_warp's checks up to pc_setpos / unit_remove_map: 1 when the unit cannot be warped (not on a map, monster
    /// on MF_MONSTER_NOTELEPORT without a master, MF_NOBRANCH with mob_warp&amp;4, player on MF_NOTELEPORT), 2 when no
    /// cell is free; else the cell (x or y below 0: a random cell; a cell that cannot be reached: one within 4 cells,
    /// except for NPCs).
    /// </summary>
    public static WarpPlan PlanWarp(GameWorld world, Unit bl, MapInstance from, MapInstance to, int x, int y, IRandom rnd)
    {
        var bc = world.Data.Battle;
        switch (bl)
        {
            case Mob { MasterId: 0 }: // a slave warps anyway (unit.cpp:1448, 1451)
                if (world.MapFlags.On(from.Name, MapFlags.MonsterNoTeleport)) return new(1, x, y);
                if (to != from && world.MapFlags.On(to.Name, MapFlags.NoBranch) && (bc.Get("mob_warp", 0) & 4) != 0) return new(1, x, y);
                break;
            case Player:
                if (world.MapFlags.On(from.Name, MapFlags.NoTeleport)) return new(1, x, y);
                break;
        }
        if (x < 0 || y < 0)
        { // Random map position.
            if (!SearchFreeCell(to.Cells, bc, rnd, ref x, ref y, -1, -1)) return new(2, x, y);
        }
        else if (bl is not Npc && !to.Cells.Walkable(x, y))
        { // Invalid target cell
            if (!SearchFreeCell(to.Cells, bc, rnd, ref x, ref y, 4, 4)) return new(2, x, y); // Can't find a nearby cell
        }
        return new(0, x, y);
    }

    /// <summary>
    /// unit_warp of a monster or NPC on its own map (after PlanWarp): unit_remove_map (CLR_OUTSIGHT), the new cell,
    /// a monster drops a target out of AREA_SIZE when slave_stick_with_master is on, map_addblock and clif_spawn.
    /// </summary>
    public static void WarpOnMap(MapInstance map, Unit bl, int x, int y)
    {
        if (bl is Mob or Npc) Combat.StopWalking(map, bl, StopFlag.None);
        var shown = map.Find(bl.Id) == bl;
        if (shown) map.SendArea(bl.X, bl.Y, new ZcNotifyVanish { Gid = (uint)bl.Id, Type = (byte)VanishType.OutOfSight }, bl);
        if (shown) map.MoveBlock(bl, x, y);
        else { bl.X = x; bl.Y = y; }
        if (bl is Mob md && map.Data?.Battle.Get("slave_stick_with_master", 0) is > 0 && md.TargetId != 0
            && (map.Find(md.TargetId) is not { } tbl || !MapInstance.InArea(tbl.X, tbl.Y, md.X, md.Y)))
            md.TargetId = 0; // If slaves are set to stick with their master they should drop target if recalled at range
        if (!shown || bl is Npc { Visible: false } or Npc { IsInvisible: true }) return;
        map.SendArea(bl.X, bl.Y, bl.AppearPacket(map.Now, true), bl); // clif_spawn
        if (bl is Mob sm) MobName.SendArea(map, sm);
    }

    public const int MaxEnchantGrade = 4; // mmo.hpp MAX_ENCHANTGRADE = ENCHANTGRADE_A (RENEWAL)

    /// <summary>The item_tmp of getitem2 / rentitem2 for the item's type: refine capped for gear, eggs and the rest identified.</summary>
    public static InventoryItem ItemFor(ItemData d, int iden, int refine, int attr, int[] cards)
    {
        if (d.Type is ItemType.Weapon or ItemType.Armor or ItemType.ShadowGear)
        {
            if (refine > MaxRefine) refine = MaxRefine;
        }
        else if (d.Type == ItemType.PetEgg)
        {
            iden = 1;
            refine = 0;
        }
        else
        {
            iden = 1;
            refine = attr = 0;
        }
        return new InventoryItem { NameId = d.Id, Identify = iden != 0, Refine = (byte)refine, Attribute = (byte)attr, Cards = [.. cards] };
    }

    /// <summary>
    /// getitem2's loop: amount at once when stackable (itemdb_isstackable2), else one by one; a pet egg becomes a pet
    /// (pet_create_egg), the rest goes through pc_additem. The first failure is sent (clif_additem) and returned.
    /// </summary>
    public static AddItemResult GiveItems(Player sd, GameData data, ItemData d, InventoryItem item, int amount)
    {
        var getCount = InventoryOps.IsStackable(d) ? amount : 1;
        for (var i = 0; i < amount; i += getCount)
        {
            if (PetPort.CreateEgg(sd, data, d.Id)) continue; // if not pet egg
            var flag = InventoryOps.Add(sd, data, item, getCount);
            if (flag != AddItemResult.Success)
            {
                sd.Send(InventoryOps.PickupAck(item, d, 0, (byte)flag)); // clif_additem(sd, 0, 0, flag)
                return flag;
            }
        }
        return AddItemResult.Success;
    }

    /// <summary>rentitem / rentitem2: one item expiring after seconds (pc_additem, clif_additem on failure).</summary>
    public static AddItemResult RentItem(Player sd, GameData data, ItemData d, InventoryItem item, int seconds)
    {
        item.ExpireTime = WallClock.Of(sd).GetUtcNow().UtcDateTime.AddSeconds(seconds); // (uint32)(time(nullptr) + seconds)
        item.Bound = 0;
        var flag = InventoryOps.Add(sd, data, item, 1);
        if (flag != AddItemResult.Success) sd.Send(InventoryOps.PickupAck(item, d, 0, (byte)flag));
        return flag;
    }

    // e_option (status.hpp:3023-3063)
    private const int EfstRiding = 27, EfstFalcon = 28, EfstWugRider = 357; // efst_type (status.hpp)
    private const int SkillKnRiding = 63, SkillHtFalcon = 127, SkillRkDragonTraining = 2007, SkillNcMadoLicence = 2255;
    private const long MapIdThirdMask = 0xffff;

    private static int SkillLv(Player sd, int id) => sd.Skills.GetValueOrDefault(id);

    /// <summary>
    /// pc_setoption: sd->sc.option = type and clif_changeoption; mounting or dismounting a Peco or dragon (with
    /// RK_DRAGONTRAINING) or a warg shows EFST_RIDING / EFST_WUGRIDER and recalculates; the falcon icon; Mado Gear
    /// starts or ends SC_MADOGEAR (val1 = subtype).
    /// </summary>
    public static void SetOption(Player sd, GameData data, int type, int subtype = 0)
    {
        var pType = sd.Character.Option;
        // Option has to be changed client-side before the class sprite or it won't always work (eg: Wedding sprite) [Skotlex]
        sd.Character.Option = type;
        var map = sd.OnMap ? sd.Map : null;
        if (map is not null) Status.StatusChange.ChangeOption(map, sd);
        var dragonTraining = SkillLv(sd, SkillRkDragonTraining) > 0;
        void Load(int efst, bool on) { if (map is not null) Status.StatusChange.Icon(map, sd, efst, on, 0, 0, 0, 0); } // clif_status_load
        if ((type & OptionRiding) != 0 && (pType & OptionRiding) == 0 || (type & OptionDragon) != 0 && (pType & OptionDragon) == 0 && dragonTraining)
        { // Mounting
            Load(EfstRiding, true);
            Status.StatusNotify.Recalc(sd, data);
        }
        else if ((type & OptionRiding) == 0 && (pType & OptionRiding) != 0 || (type & OptionDragon) == 0 && (pType & OptionDragon) != 0 && dragonTraining)
        { // Dismount
            Load(EfstRiding, false);
            Status.StatusNotify.Recalc(sd, data);
        }
        if ((type & OptionFalcon) != 0 && (pType & OptionFalcon) == 0) Load(EfstFalcon, true); // Falcon ON
        else if ((type & OptionFalcon) == 0 && (pType & OptionFalcon) != 0) Load(EfstFalcon, false); // Falcon OFF
        if ((type & OptionWugRider) != 0 && (pType & OptionWugRider) == 0)
        { // Mounting
            Load(EfstWugRider, true);
            Status.StatusNotify.Recalc(sd, data);
        }
        else if ((type & OptionWugRider) == 0 && (pType & OptionWugRider) != 0)
        { // Dismount
            Load(EfstWugRider, false);
            Status.StatusNotify.Recalc(sd, data);
        }
        var mado = data.StatusChanges.IdOf("SC_MADOGEAR");
        if (map is not null && mado >= 0)
        {
            if ((type & OptionMadogear) != 0 && (pType & OptionMadogear) == 0)
            {
                Status.StatusChange.Start(map, sd, sd, mado, 10000, subtype, Status.StatusChange.Infinite); // sc_start(.., 100, ..)
                Status.BonusScripts.Clear(map, sd, data, Status.BonusScripts.BsfRemOnMadogear); // status_change_start SC_MADOGEAR (status.cpp:10742)
            }
            else if ((type & OptionMadogear) == 0 && (pType & OptionMadogear) != 0)
            {
                Status.StatusChange.End(map, sd, mado);
                Status.BonusScripts.Clear(map, sd, data, Status.BonusScripts.BsfRemOnMadogear); // status_change_end SC_MADOGEAR (status.cpp:13997)
            }
        }
        FlyingLook(map, sd, data, type, pType);
    }

    private const int JobStarGladiator2 = 4048; // enum e_job (mmo.hpp)

    /// <summary>
    /// pc_setoption's flying look (pc.cpp:11231-11252): OPTION_FLYING on shows JOB_STAR_GLADIATOR2, off shows the class
    /// again (status_set_viewdata); not while disguised. unit_stop_attack, clif_changelook LOOK_BASE, the clothes colour
    /// and body style when set, then clif_skillinfoblock. The look is not kept: like rathena, a player who comes into
    /// view later gets the class (sd->vd.look[LOOK_BASE] is not changed for the flying sprite).
    /// </summary>
    private static void FlyingLook(MapInstance? map, Player sd, GameData data, int type, int pType)
    {
        var newLook = 0;
        if ((type & OptionFlying) != 0 && (pType & OptionFlying) == 0) newLook = JobStarGladiator2;
        else if ((type & OptionFlying) == 0 && (pType & OptionFlying) != 0) newLook = -1;
        if (sd.Disguise != 0 || newLook == 0) return; // Disguises break sprite changes
        var c = sd.Character;
        if (newLook < 0) // Restore normal look.
        {
            ViewData.Reset(sd); // status_set_viewdata(sd, sd->status.class_): ends a changebase too
            newLook = sd.ViewClass;
        }
        if (map is not null) Combat.StopAttack(map, sd); // to prevent wedding/santa attacks
        void Look(byte look, int val)
        {
            var packet = new ZcSpriteChange2 { Aid = (uint)sd.Id, Type = look, Val = (uint)val };
            if (map is not null && sd.OnMap) Disguise.SendAreaWos(map, sd, sd.X, sd.Y, packet, x => x.Aid = Disguise.SelfId(sd));
            else sd.Send(packet);
        }
        Look((byte)PlayerLook.LookBase, newLook);
        var clothes = PlayerLook.IgnoresPalette(data, type) ? 0 : c.ClothesColor;
        if (clothes != 0) Look((byte)PlayerLook.LookClothesColor, clothes);
        if (c.Body != 0) Look((byte)PlayerLook.LookBody2, c.Body);
        Skills.SkillTree.SendList(sd, data); // Skill list needs to be updated after base change.
    }

    /// <summary>pc_setfalcon: a falcon with HT_FALCON, or none.</summary>
    public static void SetFalcon(Player sd, GameData data, bool flag)
    {
        var option = sd.Character.Option;
        if (flag)
        {
            if (SkillLv(sd, SkillHtFalcon) > 0) SetOption(sd, data, option | OptionFalcon); // add falcon if he have the skill
        }
        else if ((option & OptionFalcon) != 0) SetOption(sd, data, option & ~OptionFalcon); // remove falcon
    }

    /// <summary>pc_setriding: a Peco with KN_RIDING, or none; nothing while SC_ALL_RIDING is on.</summary>
    public static void SetRiding(Player sd, GameData data, bool flag)
    {
        if (Options(sd, data).Mounting) return;
        var option = sd.Character.Option;
        if (flag)
        {
            if (SkillLv(sd, SkillKnRiding) > 0) SetOption(sd, data, option | OptionRiding); // add peco
        }
        else if ((option & OptionRiding) != 0) SetOption(sd, data, option & ~OptionRiding);
    }

    private static bool IsThirdJob(Player sd, GameData data, string mapId) =>
        data.Jobs.Get(sd.Character.Class) is { } job && data.Jobs.IsJob(job.MapId, MapIdThirdMask, mapId);

    /// <summary>pc_setmadogear: Mechanics only; on with NC_MADOLICENCE (type MADO_*), or off.</summary>
    public static void SetMadogear(Player sd, GameData data, bool flag, int type)
    {
        if (!IsThirdJob(sd, data, "MECHANIC")) return;
        var option = sd.Character.Option;
        if (flag)
        {
            if (SkillLv(sd, SkillNcMadoLicence) > 0) SetOption(sd, data, option | OptionMadogear, type);
        }
        else if ((option & OptionMadogear) != 0) SetOption(sd, data, option & ~OptionMadogear);
    }

    /// <summary>
    /// setdragon: false without RK_DRAGONTRAINING or for a non-Rune Knight; a mounted dragon is released, else the
    /// dragon of color 1..5 (0 or unknown: green) is mounted.
    /// </summary>
    public static bool SetDragon(Player sd, GameData data, int color, out bool unknownColor)
    {
        unknownColor = false;
        if (SkillLv(sd, SkillRkDragonTraining) <= 0 || !IsThirdJob(sd, data, "RUNE_KNIGHT")) return false; // Doesn't have the skill or it's not a Rune Knight
        var option = sd.Character.Option;
        if ((option & OptionDragon) != 0)
        { // Is mounted; release
            SetOption(sd, data, option & ~OptionDragon);
            return true;
        }
        var dragon = OptionDragon1;
        if (color != 0)
        {
            dragon = color switch { 1 => OptionDragon1, 2 => 0x00800000, 3 => 0x01000000, 4 => 0x02000000, 5 => 0x04000000, _ => 0 };
            if (dragon == 0)
            {
                unknownColor = true;
                dragon = OptionDragon1;
            }
        }
        SetOption(sd, data, option | dragon);
        return true;
    }

    // ---- getequiprefinecost, nude, delequip, classchange

    /// <summary>
    /// getequiprefinecost: -1 for a cost type out of range, nothing worn at the EQI slot or no refine entry; else the
    /// material's item id (info 0, REFINE_MATERIAL_ID; 0 for none) or zeny (info 1, REFINE_ZENY_COST). Null for another
    /// info value.
    /// </summary>
    public static int? EquipRefineCost(Player sd, GameData data, int slot, int type, int info)
    {
        if (type is < 0 or > (int)RefineCostType.Enriched) return -1; // REFINE_COST_MAX
        InventoryItem? it = null;
        if (slot >= 0 && slot < EquipSlots.Max) it = sd.EquippedAt(EquipSlots.Bitmask[slot]); // equip_index_check + pc_checkequip
        if (it is null || data.Items.Get(it.NameId) is not { } d) return -1;
        if (data.Refine.Next(d, it.Refine) is not { } level) return -1;
        if (level.Costs.FirstOrDefault(c => (int)c.Type == type) is not { } cost) return -1;
        return info switch
        {
            0 => cost.Material.Length == 0 ? 0 : data.Items.Get(cost.Material)?.Id ?? 0,
            1 => cost.Price,
            _ => null,
        };
    }

    /// <summary>nude: every worn item is taken off (pc_unequipitem flag 2), then one status_calc_pc.</summary>
    public static void Nude(Player sd, GameData data)
    {
        var calc = false;
        for (var i = 0; i < EquipSlots.Max; i++)
        {
            if (sd.EquippedAt(EquipSlots.Bitmask[i]) is not { } it) continue;
            calc = true;
            InventoryOps.Unequip(sd, data, it, notify: true, recalc: false);
        }
        if (calc)
        {
            Status.StatusNotify.Recalc(sd, data);
            Skills.UnitSkill.CheckAllowSkill(sd, data);
        }
    }

    /// <summary>
    /// delequip: the item worn at the EQI slot is taken off (with the recalc) and deleted (deleteType 2); null when
    /// nothing is worn there, else whether pc_delitem worked.
    /// </summary>
    public static bool? DeleteEquip(Player sd, GameData data, int slot)
    {
        InventoryItem? it = null;
        if (slot >= 0 && slot < EquipSlots.Max) it = sd.EquippedAt(EquipSlots.Bitmask[slot]);
        if (it is null) return null;
        InventoryOps.Unequip(sd, data, it); // recalculate bonus
        return InventoryOps.Delete(sd, data, it.Index, 1, 2);
    }

    /// <summary>
    /// clif_class_change: ZC_NPCSPRITE_CHANGE for the NPC to the area (or the player alone); nothing for a player job,
    /// which would show a missing sprite.
    /// </summary>
    public static void ClassChange(MapInstance map, GameData data, Unit nd, int classId, Player? self)
    {
        if (data.Jobs.Get(classId) is not null) return; // pcdb_checkid: player classes yield missing sprites
        var p = new ZcNpcspriteChange { Gid = (uint)nd.Id, Type = 0, ClassId = (uint)classId };
        if (self is not null) self.Send(p);
        else map.SendArea(nd.X, nd.Y, p, nd as Npc);
    }

    // ---- readbook, open_quest_ui, unitstopwalk, getexp2

    /// <summary>clif_readbook: ZC_READ_BOOK to the player.</summary>
    public static void ReadBook(Player sd, int bookId, int page) =>
        sd.Send(new ZcReadBook { BookId = (uint)bookId, Page = (uint)page });

    private const sbyte OutUiQuest = 6; // out_ui_type (clif.hpp:1415-1426)

    /// <summary>open_quest_ui: clif_ui_open(OUT_UI_QUEST, questId); false when questId is not 0 and not among the quests in progress.</summary>
    public static bool OpenQuestUi(Player sd, int questId, bool check = true)
    {
        var has = questId == 0 || !check || Quests.QuestLog.Of(sd).Entries.Any(e => e.State != Quests.QuestState.Complete && e.QuestId == questId); // ARR_FIND over avail_quests
        sd.Send(new ZcUiOpen { UiType = OutUiQuest, Data = questId });
        return has;
    }

    /// <summary>
    /// unitstopwalk: ud->state.force_walk off, then unit_stop_walking with the USW_* flags; false when the unit was not
    /// walking (unit_stop_walking returns 0 without a walk timer unless USW_FORCE_STOP).
    /// </summary>
    public static bool StopWalk(MapInstance map, Unit bl, int flag)
    {
        bl.ForceWalk = false;
        var walking = bl.WalkTimer is { IsCancelled: false };
        if (!walking && (flag & 0x8) == 0) return false;
        map.StopWalking(bl, sendStop: (flag & 0x1) != 0, moveFullCell: (flag & 0x4) != 0);
        return true;
    }

    /// <summary>getexp2: gains with pc_gainexp flag 2 (no quest rate, no homunculus share), losses with pc_lostexp.</summary>
    public static void ChangeExp(Player sd, GameData data, long baseExp, long jobExp)
    {
        if (baseExp > 0) Status.Experience.Gain(sd, data, baseExp, 0, Status.Experience.GainFlag.Param);
        else if (baseExp < 0) Status.Experience.Lose(sd, -baseExp, 0);
        if (jobExp > 0) Status.Experience.Gain(sd, data, 0, jobExp, Status.Experience.GainFlag.Param);
        else if (jobExp < 0) Status.Experience.Lose(sd, 0, -jobExp);
    }

    // ---- checkcell, getbaseexp_ratio

    /// <summary>map_getcellp for a cell_chk (CELL_GETTYPE 0 .. CELL_CHKNOBUYINGSTORE 16).</summary>
    public static int GetCell(MapInstance map, int x, int y, int chk)
    {
        var cells = map.Cells;
        //NOTE: this intentionally overrides the last row and column
        if (x < 0 || x >= cells.Width - 1 || y < 0 || y >= cells.Height - 1) return chk == 6 ? 1 : 0; // CELL_CHKNOPASS
        bool Has(int cell) => cells.HasCell(x, y, cell);
        var walk = Has(MapCells.CellWalkable);
        var shoot = Has(MapCells.CellShootable);
        return chk switch
        {
            0 => Walls.GatType(cells, x, y), // CELL_GETTYPE
            1 => !walk && !shoot ? 1 : 0, // CELL_CHKWALL
            2 => Has(MapCells.CellWater) ? 1 : 0,
            3 => !walk && shoot ? 1 : 0, // CELL_CHKCLIFF
            4 or 5 => walk ? 1 : 0, // CELL_CHKPASS, CELL_CHKREACH
            6 or 7 => walk ? 0 : 1, // CELL_CHKNOPASS, CELL_CHKNOREACH
            9 => map.IsNpcCell(x, y) ? 1 : 0, // CELL_CHKNPC
            10 => Has(MapCells.CellBasilica) ? 1 : 0,
            11 => Has(MapCells.CellLandProtector) ? 1 : 0,
            12 => Has(MapCells.CellNoVending) ? 1 : 0,
            13 => Has(MapCells.CellNoChat) ? 1 : 0,
            14 => Has(MapCells.CellMaelstrom) ? 1 : 0,
            15 => Has(MapCells.CellIceWall) ? 1 : 0,
            16 => Has(MapCells.CellNoBuyingStore) ? 1 : 0,
            _ => 0, // CELL_CHKSTACK without CELL_NOSTACK, unknown
        };
    }

    /// <summary>getbaseexp_ratio: percent of the base exp the class needs at level (job_db base_exp[level - 1]).</summary>
    public static long BaseExpRatio(GameData data, int classId, int level, int percent)
    {
        var classExp = data.Jobs.Get(classId) is { } job && level >= 1 && level <= JobInfo.MaxLevel ? job.BaseExp[level - 1] : 0;
        return classExp <= 0 ? 0 : (long)(classExp * percent / 100.0);
    }
}
