// More of what the unit script commands do. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp sc_start 12401-12466, sc_end 12471-12519, sc_end_class 12525-12547 with
//    StatusDatabase::changeSkillTree (status.cpp:1103-1119) and status_change_clear type 3, montransform,
//    soundeffect / soundeffectall 15281-15353, viewpoint / viewpointmap 6977-7024, dispbottom 15796-15816,
//    showdigit 22745-22786, removespecialeffect, isnpccloaked (npc.cpp:1003-1009 npc_is_cloaked),
//    enableitemuse / disableitemuse 8820-8834, isequippedcnt 16722-16764, warpparty 5781-5933, warpguild 5938-6001,
//    areawarp 5695-5740 with buildin_areawarp_sub, setnpcdisplay (npc.cpp npc_setdisplayname 5065-5073,
//    npc_setclass 5079-5089), npcspeed, npcwalkto, npcstop, unitwalk / unitwalkto
//  - src/map/unit.cpp unit_walktoxy_timer (force_walk, walk_done_event 645-662)
//  - src/map/clif.cpp clif_soundeffect 9687-9697, clif_viewpoint 2718-2730, clif_messagecolor_target 9781-9802,
//    clif_showdigit 19016-19023, clif_specialeffect_remove 9757-9777, the size effects of clif_getareachar_unit
//
// Left out: teleport_on_portal for warpparty RandomAll (cells with an OnTouch NPC are not avoided); unitwalkto walks onto the
// target's cell (unit_walktobl's range and chase are not used); the size effect for players who see the NPC later;
// sd->npc_item_flag is reset when a player clicks an NPC (rathena: every script run for the player); the item-skill
// check of clif.cpp:12907 does not read it.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static partial class ScriptUnits
{
    /// <summary>SC_COMMON_MAX (status.hpp:250, SC_STONEWAIT).</summary>
    private const int ScCommonMax = 11;
    /// <summary>MOBID_EMPERIUM (mob.hpp).</summary>
    /// <summary>EF_BABYBODY2 / EF_GIANTBODY2 (script.hpp e_effect).</summary>
    private const int EfBabyBody2 = 421, EfGiantBody2 = 423;
    /// <summary>MIN_WALK_SPEED / MAX_WALK_SPEED (mmo.hpp:95-96).</summary>

    // ---- status changes

    /// <summary>sc_start on any unit: no duration with val1 above 0 takes skill_get_time of the status's skill.</summary>
    public static bool StartStatus(MapInstance map, Unit bl, GameData data, int type, int durationMs, int val1, int val2, int val3,
        int val4, int rate, int flag)
    {
        long tick = durationMs;
        if (tick == 0 && val1 > 0 && data.StatusChanges.Get(type) is { Skill: > 0 } scdb)
            tick = Skills.UnitSkill.Time(map, scdb.Skill, val1); // there isn't a duration specified, get it from the skill_db
        return StatusChange.Start(map, bl, bl, type, Math.Min(rate, 10000), val1, val2, val3, val4, tick, (ScStart)flag);
    }

    public enum EndResult { Ok, Unknown, CannotClear }

    /// <summary>sc_end: one status (its values zeroed so a status without a limit ends), or status_change_clear(bl, 3).</summary>
    public static EndResult EndStatus(MapInstance map, Unit bl, GameData data, int type)
    {
        if (type >= 0)
        {
            if (bl.Sc.Get(type) is not { } sce) return EndResult.Ok;
            if (data.StatusChanges.Get(type) is not { } scdb) return EndResult.Unknown;
            if (scdb.Flags.Contains("NoClearBuff") && scdb.Flags.Contains("NoForcedEnd")) return EndResult.CannotClear;
            sce.Val1 = sce.Val2 = sce.Val3 = sce.Val4 = 0;
            StatusChange.End(map, bl, type);
            return EndResult.Ok;
        }
        // status_change_clear(bl, 3): remove all effects but the NoClearBuff ones
        foreach (var e in bl.Sc.All.ToList())
        {
            if (data.StatusChanges.Get(e.Type) is { } db && db.Flags.Contains("NoClearBuff")) continue;
            StatusChange.End(map, bl, e.Type);
        }
        return EndResult.Ok;
    }

    /// <summary>StatusDatabase::changeSkillTree: the statuses of the job tree's skills (above SC_COMMON_MAX) end.</summary>
    public static void EndClassStatuses(MapInstance map, Player sd, GameData data, int job)
    {
        foreach (var skillId in data.SkillTree.Of(job > 0 ? job : sd.Character.Class).Keys)
        {
            var sc = data.Skills.Get(skillId)?.Sc ?? -1;
            if (sc > ScCommonMax && sd.Sc.Has(sc)) StatusChange.End(map, sd, sc);
        }
    }

    /// <summary>map_flag_gvg2: MF_GVG, MF_GVG_TE, MF_GVG_CASTLE or MF_GVG_TE_CASTLE.</summary>
    public static bool IsGvg2(GameWorld world, string map) =>
        world.MapFlags.On(map, MapFlags.Gvg) || world.MapFlags.On(map, MapFlags.GvgTe) || world.MapFlags.On(map, MapFlags.GvgCastle) || world.MapFlags.On(map, MapFlags.GvgTeCastle);

    /// <summary>montransform with a duration: SC_(ACTIVE_)MONSTER_TRANSFORM, then the extra status. False on a GvG map.</summary>
    public static bool Transform(MapInstance map, GameWorld world, Player sd, int mobId, int tick, int type, int val1, int val2, int val3,
        int val4, bool active)
    {
        var data = world.Data;
        if (data.Battle.Get("mon_trans_disable_in_gvg", 0) != 0 && IsGvg2(world, map.Name))
        {
            sd.Send(new ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(data.Msg(731)) }); // Transforming into monster is not allowed in Guild Wars.
            return false;
        }
        if (sd.Disguise != 0) // script.cpp:23834-23837
        {
            sd.Send(new ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(data.Msg(729)) }); // Cannot transform into monster while in disguise.
            return false;
        }
        var sc = data.StatusChanges.IdOf(active ? "ACTIVE_MONSTER_TRANSFORM" : "MONSTER_TRANSFORM");
        if (sc >= 0)
        {
            StatusChange.End(map, sd, sc); // Clear previous
            StatusChange.Start(map, null, sd, sc, 10000, mobId, type, 0, 0, tick); // sc_start2(nullptr, sd, sc, 100, mob_id, type, tick)
        }
        if (type >= 0) StatusChange.Start(map, null, sd, type, 10000, val1, val2, val3, val4, tick);
        return true;
    }

    // ---- what players see and hear

    /// <summary>clif_soundeffect: ZC_SOUND, the unit's id in it.</summary>
    public static ZcSound SoundPacket(Unit bl, string file, int type) =>
        new() { FileName = System.Text.Encoding.Latin1.GetBytes(file), Act = (byte)type, Term = 0, Aid = (uint)bl.Id };

    /// <summary>soundeffectall to a map or part of it: soundeffect_sub, each player hears it as its own (SELF).</summary>
    public static void SoundMap(MapInstance map, string file, int type, int x0, int y0, int x1, int y1)
    {
        foreach (var p in map.Players)
            if (p.OnMap && (x1 < 0 || (p.X >= Math.Min(x0, x1) && p.X <= Math.Max(x0, x1) && p.Y >= Math.Min(y0, y1) && p.Y <= Math.Max(y0, y1))))
                p.Send(SoundPacket(p, file, type));
    }

    /// <summary>clif_viewpoint (ZC_COMPASS).</summary>
    public static ZcCompass ViewPointPacket(int npcId, int type, int x, int y, int id, int color) =>
        new() { NpcId = (uint)npcId, Type = (uint)type, X = (ushort)x, Y = (ushort)y, MarkId = (byte)id, Color = (uint)color };

    /// <summary>dispbottom: clif_messagecolor(sd, color, message, rgb2bgr, SELF).</summary>
    public static ZcNpcChat MessagePacket(Player sd, byte[] message, bool colored, int color)
    {
        var c = colored ? (uint)(((color & 0x0000FF) << 16) | (color & 0x00FF00) | ((color & 0xFF0000) >> 16)) : ColorLightGreen; // RGB to BGR
        var text = message.Length > ChatBufMax - 4 ? message[..(ChatBufMax - 4)] : message; // CHAT_SIZE_MAX - 12
        return new ZcNpcChat { Gid = (uint)sd.Id, Color = c, Message = text };
    }

    /// <summary>enable_items / disable_items.</summary>
    public static void SetItemUse(Player p, bool enabled) => Of(p).ItemUse = enabled;

    /// <summary>A new script for the player: sd->npc_item_flag back to item_enabled_npc.</summary>
    public static void ResetItemUse(Player p)
    {
        if (States.TryGetValue(p, out var s)) s.ItemUse = null;
    }

    /// <summary>sd->npc_item_flag: items may be used while an NPC talks to the player.</summary>
    public static bool ItemUseAllowed(Player p, GameData data) =>
        States.TryGetValue(p, out var s) && s.ItemUse is { } v ? v : data.Battle.Get("item_enabled_npc", 0) != 0; // RENEWAL default 0

    /// <summary>isequippedcnt: an item counts its amount when equipped; a card counts each slot it is in.</summary>
    public static int EquippedCount(Player sd, GameData data, IReadOnlyList<int> ids)
    {
        var ret = 0;
        foreach (var id in ids)
            foreach (var it in sd.Inventory)
            {
                if (it.Equip == 0 || data.Items.Get(it.NameId) is null) continue;
                if (data.Items.Get(id) is not { Type: ItemType.Card })
                {
                    if (it.NameId == id) ret += it.Amount; // no card: count amount in inventory
                }
                else
                {
                    if (IsSpecial(it.Cards[0])) continue; // no cards
                    foreach (var c in it.Cards)
                        if (c == id) ret++;
                }
            }
        return ret;
    }

    /// <summary>itemdb_isspecial: CARD0_FORGE 0x00FF, CARD0_CREATE 0x00FE, CARD0_PET 0x0100.</summary>
    private static bool IsSpecial(int card0) => card0 is 0x00FF or 0x00FE or 0x0100;

    // ---- warps

    /// <summary>pc_setpos(CLR_TELEPORT) queued from any thread; false when the cell cannot be used.</summary>
    private static bool SetPos(GameWorld world, Player p, string map, int x, int y)
    {
        if (world.Map(map) is not { } target) return false;
        if ((x != 0 || y != 0) && !target.Cells.Walkable(x, y)) return false;
        _ = world.WarpAsync(p, map, x, y, target.Random);
        return true;
    }

    /// <summary>pc_randomwarp(sd, CLR_TELEPORT): a random cell of the player's own map.</summary>
    private static bool RandomWarp(GameWorld world, Player p) =>
        p.Map is { } m && Items.ItemUse.RandomWarp(world, m, p);

    /// <summary>buildin_warpparty for the members of party. False when a warp failed (the command fails).</summary>
    public static bool WarpParty(GameWorld world, Social.PartyView party, string str, int x, int y, string? fromMap, int rx, int ry,
        Player? sd, IRandom rnd)
    {
        var type = str switch { "Random" => 0, "SavePointAll" => 1, "SavePoint" => 2, "Leader" => 3, "RandomAll" => 4, _ => 5 };
        string? mapName = null;
        switch (type)
        {
            case 2:
                if (sd is null) return false; // "SavePoint" uses save point of the currently attached player
                break;
            case 3:
                if (party.Members.FirstOrDefault(m => m.Leader) is not { Player: { Map: { } lm } leader }) return false; // leader not online
                mapName = lm.Name;
                x = leader.X;
                y = leader.Y;
                break;
            case 4:
            {
                if (sd?.Map is not { } sm) return false;
                if (world.MapFlags.On(sm.Name, MapFlags.NoWarp) || world.MapFlags.On(sm.Name, MapFlags.NoTeleport)) return false;
                mapName = sm.Name;
                var i = 0;
                do
                {
                    x = rnd.Between(1, sm.Cells.Width - 1);
                    y = rnd.Between(1, sm.Cells.Height - 1);
                } while (!sm.Cells.Walkable(x, y) && i++ < 1000);
                if (i >= 1000) return false;
                break;
            }
            case 5:
                if (world.Map(str) is null) return false; // invalid map
                mapName = str;
                break;
        }
        foreach (var m in party.Members)
        {
            if (m.Player is not { } pl || pl.Character.PartyId != party.Id) continue;
            var on = pl.Map?.Name ?? pl.Character.LastMap;
            if (fromMap is not null && !string.Equals(GameWorld.MapName(fromMap), on, StringComparison.OrdinalIgnoreCase)) continue;
            if (pl.IsDead) continue;
            var ok = true;
            switch (type)
            {
                case 0:
                    if (!world.MapFlags.On(on, MapFlags.NoWarp)) ok = RandomWarp(world, pl);
                    break;
                case 1:
                    if (!world.MapFlags.On(on, MapFlags.NoReturn)) ok = SetPos(world, pl, pl.Character.SaveMap, pl.Character.SaveX, pl.Character.SaveY);
                    break;
                case 2:
                    if (!world.MapFlags.On(on, MapFlags.NoReturn)) ok = SetPos(world, pl, sd!.Character.SaveMap, sd.Character.SaveX, sd.Character.SaveY);
                    break;
                default:
                    if (type == 3 && m.Leader) continue;
                    if (type == 4 && pl == sd) { ok = SetPos(world, pl, mapName!, x, y); break; }
                    if (!world.MapFlags.On(on, MapFlags.NoReturn) && !world.MapFlags.On(on, MapFlags.NoWarp) && JobCanEnter(world, pl, mapName!))
                    {
                        int nx = x, ny = y;
                        if (rx != 0 || ry != 0)
                        {
                            var cells = world.Map(mapName!)!.Cells;
                            var attempts = 10;
                            do
                            {
                                nx = x + rnd.Between(-rx, rx);
                                ny = y + rnd.Between(-ry, ry);
                            } while (--attempts > 0 && !cells.Walkable(nx, ny));
                            if (attempts == 0) { nx = x; ny = y; } // keep the original coordinates
                        }
                        ok = SetPos(world, pl, mapName!, nx, ny);
                    }
                    break;
            }
            if (!ok)
            {
                if (type is 4 or 5 && (rx != 0 || ry != 0)) continue;
                return false;
            }
        }
        return true;
    }

    /// <summary>buildin_warpguild for every online member of guildId. False for an unknown map.</summary>
    public static bool WarpGuild(GameWorld world, int guildId, string str, int x, int y, Player? sd)
    {
        var type = str switch { "Random" => 0, "SavePointAll" => 1, "SavePoint" => 2, _ => 3 };
        if (type == 2 && sd is null) return true;
        if (type == 3 && world.Map(str) is null) return false;
        foreach (var pl in world.Online.ToList())
        {
            if (pl.Character.GuildId != guildId) continue;
            var on = pl.Map?.Name ?? pl.Character.LastMap;
            switch (type)
            {
                case 0:
                    if (!world.MapFlags.On(on, MapFlags.NoWarp)) RandomWarp(world, pl);
                    break;
                case 1:
                    if (!world.MapFlags.On(on, MapFlags.NoReturn)) SetPos(world, pl, pl.Character.SaveMap, pl.Character.SaveX, pl.Character.SaveY);
                    break;
                case 2:
                    if (!world.MapFlags.On(on, MapFlags.NoReturn)) SetPos(world, pl, sd!.Character.SaveMap, sd.Character.SaveX, sd.Character.SaveY);
                    break;
                case 3:
                    if (!world.MapFlags.On(on, MapFlags.NoReturn) && !world.MapFlags.On(on, MapFlags.NoWarp) && JobCanEnter(world, pl, str))
                        SetPos(world, pl, str, x, y);
                    break;
            }
        }
        return true;
    }

    /// <summary>pc_job_can_entermap((e_job)pl_sd->status.class_, m, pc_get_group_level(pl_sd)).</summary>
    private static bool JobCanEnter(GameWorld world, Player p, string map) =>
        Api.GameApiFacade.JobCanEnterMap(world, map, p.Character.Class, world.Data.Groups.Level(p.GroupId));

    /// <summary>buildin_areawarp_sub for one player: "Random" (index 0), an area of the target map, or one cell.</summary>
    public static void AreaWarpOne(GameWorld world, Player p, string? target, int x2, int y2, int x3, int y3, IRandom rnd)
    {
        if (target is null) { RandomWarp(world, p); return; } // pc_randomwarp(sd, CLR_TELEPORT, true)
        if (x3 != 0 && y3 != 0)
        {
            var cells = world.Map(target)!.Cells;
            // choose a suitable max number of attempts
            var max = Math.Min((y3 - y2 + 1) * (x3 - x2 + 1) * 3, 1000);
            int tx, ty, j = 0;
            do
            {
                tx = rnd.Between(x2, x3);
                ty = rnd.Between(y2, y3);
                j++;
            } while (!cells.Walkable(tx, ty) && j < max);
            SetPos(world, p, target, tx, ty);
        }
        else SetPos(world, p, target, x2, y2);
    }

    // ---- NPC display and walking

    /// <summary>setnpcdisplay: npc_setdisplayname, the size and npc_setclass (unit_refresh for a size change only).</summary>
    public static void NpcDisplay(MapInstance map, Npc nd, byte[]? name, int classId, int size)
    {
        if (name is not null)
        {
            nd.NameOverride = name;
            // clif_name_area
            var shown = name.Length > 23 ? name[..23] : name;
            map.SendArea(nd.X, nd.Y, new ZcAckReqnameallNpc { Gid = nd.Id, GroupId = nd.UnitGroupId, UnitName = shown, Title = nd.Title }, nd);
        }
        if (size != -1 && size != nd.Size) nd.Size = size;
        else size = -1;
        if (classId != -1 && nd.Class != classId)
        {
            nd.ClassOverride = classId;
            RefreshSized(map, nd);
        }
        else if (size != -1) RefreshSized(map, nd); // required to update the visual size
    }

    /// <summary>unit_refresh plus clif_getareachar_unit's size effect for a small or big NPC.</summary>
    private static void RefreshSized(MapInstance map, Npc nd)
    {
        Refresh(map, nd);
        if (nd.Size == 2) map.SendArea(nd.X, nd.Y, new ZcNotifyEffect2 { Aid = (uint)nd.Id, EffectId = EfGiantBody2 }, nd);
        else if (nd.Size == 1) map.SendArea(nd.X, nd.Y, new ZcNotifyEffect2 { Aid = (uint)nd.Id, EffectId = EfBabyBody2 }, nd);
    }

    /// <summary>unit_can_reach_pos: the unit stands there or a walk path exists.</summary>
    public static bool CanReach(MapInstance map, Unit bl, int x, int y) =>
        (bl.X == x && bl.Y == y) || (map.Cells.Walkable(x, y) && PathSearchPort.Search(map.Cells, bl.X, bl.Y, x, y, false, (cx, cy) => !map.Cells.Walkable(cx, cy)) is not null);

    /// <summary>
    /// unitwalk / unitwalkto: force_walk, then the walk 50 ms later (unit_delay_walktoxy_timer); the event runs when
    /// the walk ends. Value = whether the cell (or target) can be reached.
    /// </summary>
    public static bool Walk(MapInstance map, Unit bl, GameData data, int x, int y, Unit? target, string? doneEvent)
    {
        if (bl is Npc nd) CalcNpc(nd, data);
        if (target is not null) { x = target.X; y = target.Y; }
        var reach = CanReach(map, bl, x, y);
        if (reach)
        {
            bl.ForceWalk = true;
            map.Actor.AddTimer(map.Now + 50, _ => { if (bl.Map == map) map.WalkTo(bl, x, y); }); // need timer to avoid mismatches
        }
        if (doneEvent is not null) bl.WalkDoneEvent = doneEvent;
        return reach;
    }

    /// <summary>unit_walktoxy_timer at the end of a path: force_walk off and the walk_done_event run.</summary>
    public static void WalkEnded(MapInstance map, Unit unit)
    {
        unit.ForceWalk = false;
        if (unit.WalkDoneEvent.Length == 0) return;
        var ev = unit.WalkDoneEvent; // copying is required in case someone uses unitwalkto inside the event code
        unit.WalkDoneEvent = ""; // clear the event
        map.RaiseEvent(new GameApi.UnitWalkDone(ev, unit.Id, unit is Player p ? p.CharId : 0));
    }

    /// <summary>npcstop: unit_stop_walking; flag -1 is the default (USW_FIXPOS | USW_MOVE_FULL_CELL | USW_FORCE_STOP).</summary>
    public static void NpcStop(MapInstance map, Npc nd, int flag)
    {
        if (flag < 0) flag = 0x1 | 0x4 | 0x8;
        else if ((flag & 0x8) != 0) nd.ForceWalk = false; // USW_FORCE_STOP given
        map.StopWalking(nd, sendStop: (flag & 0x1) != 0, moveFullCell: (flag & 0x4) != 0);
    }
}
