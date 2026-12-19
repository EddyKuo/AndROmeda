// PvP maps: the map property the client gets (attack cursor, PvP counter ...), the PvP ranking and its points,
// the respawn of players killed on PvP / GvG maps and the nightmare drop.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/clif.cpp:6872-6904 clif_map_property, 6920-6945 clif_pvpset, 6951-6960 clif_map_property_mapall,
//    10805-10808 and 10827-10845 (clif_parse_LoadEndAck: users_pvp, the PvP ranking timer and the map property)
//  - src/map/map.cpp:4591-4628 map_mapflag_pvp_start_sub / map_mapflag_pvp_stop_sub, 4757-4871 (map_setmapflag_sub:
//    MF_PVP, MF_GVG / MF_GVG_TE, MF_GVG_CASTLE / MF_GVG_TE_CASTLE, MF_BATTLEGROUND and MF_PVP_NIGHTMAREDROP)
//  - src/map/npc.cpp:5466-5491 (npc_parse_mapflag: pvp_nightmaredrop's "<item id|random>,<inventory|equip|all>,<per>")
//  - src/map/pc.cpp:12738-12788 pc_calc_pvprank_sub / pc_calc_pvprank / pc_calc_pvprank_timer, 10058-10132
//    (pc_dead: the nightmare drop, PvP points, the respawn of PvP / GvG / battleground deaths), 9653-9677
//    pc_respawn / pc_respawn_timer, 6137-6181 pc_dropitem (for the nightmare drop)
//  - src/map/unit.cpp:3680-3684, 3719-3720 (unit_remove_map_: the ranking timer stops, users_pvp)
// users_pvp is counted when asked (players on the map who are not invisible) instead of kept in a counter.
// @hide's ranking timer is HideChanged (atcommand.cpp:1137-1159); its users_pvp bookkeeping needs nothing, the count
// already skips OPTION_INVISIBLE.
// Left out: pk_mode's own rules (pk_mode only switches the ranking off here), disguises.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Battle;

/// <summary>The PvP and duel fields of map_session_data.</summary>
public sealed class PvpState
{
    private static readonly ConditionalWeakTable<Player, PvpState> States = new();
    public static PvpState Of(Player p) => States.GetValue(p, _ => new PvpState());

    /// <summary>sd->pvp_timer (null for INVALID_TIMER).</summary>
    internal TimerHandle? Timer;
    /// <summary>Whether pvp_timer is set (the ranking timer runs).</summary>
    public bool TimerRunning => Timer is not null;
    public int Rank { get; internal set; }
    public int LastUsers { get; internal set; }
    public int Point { get; internal set; }
    public int Won { get; internal set; }
    public int Lost { get; internal set; }
    /// <summary>sd->duel_group: the duel the player fights in, 0 for none (Battle/Duels.cs).</summary>
    public int DuelGroup { get; internal set; }
    /// <summary>sd->duel_invite: the duel that invited the player, 0 for none.</summary>
    public int DuelInvite { get; internal set; }
    /// <summary>sd->respawn_tid is set: the player comes back by themselves (PvP / GvG / battleground death).</summary>
    public bool RespawnPending { get; internal set; }
}

/// <summary>e_nightmare_drop_type (map.hpp:725-729).</summary>
[Flags]
public enum NightmareDropType { None = 0, Inventory = 0x1, Equip = 0x2, All = Inventory | Equip }

/// <summary>s_drop_list: item id (-1 random, 0 none), type and chance in 1/10000.</summary>
public readonly record struct NightmareDrop(int ItemId, NightmareDropType Type, int Per);

public static class Pvp
{
    /// <summary>e_mapflag numbers the PvP code reads besides those in World/MapFlags.cs.</summary>
    public const int MfPartyLock = 14, MfPvpNightmareDrop = 35, MfNoDrop = 38, MfPvpNoCalcRank = 50, MfNoUseCart = 54,
        MfNoSunMoonStarMiracle = 56, MfForceMinEffect = 57, MfNoLockOn = 58, MfNoCostume = 61;

    /// <summary>map_property (clif.hpp:365-374).</summary>
    public const int PropertyNothing = 0, PropertyFreePvpZone = 1, PropertyAgitZone = 3;

    /// <summary>PVP_CALCRANK_INTERVAL (pc.cpp:77).</summary>
    public const int CalcRankInterval = 1000;

    /// <summary>MAX_DROP_PER_MAP (map.hpp:79).</summary>
    public const int MaxDropPerMap = 48;

    /// <summary>mapdata->drop_list of each map (MF_PVP_NIGHTMAREDROP).</summary>
    private static readonly ConditionalWeakTable<MapFlags, ConcurrentDictionary<string, List<NightmareDrop>>> DropLists = new();

    private static string Key(string map) => GameWorld.MapName(map).ToLowerInvariant();

    /// <summary>pc_isinvisible.</summary>
    public static bool IsInvisible(Player p) => (p.Character.Option & OptionInvisible) != 0;

    /// <summary>mapdata->users_pvp: the players on the map who are not invisible.</summary>
    public static int UsersPvp(MapInstance map) => map.Players.Count(p => p.OnMap && !IsInvisible(p));

    // ------------------------------------------------------------------ map property

    /// <summary>clif_map_property: ZC_MAPPROPERTY_R2 with the property and the flags of the map (and of sd's duel).</summary>
    public static ZcMappropertyR2 PropertyPacket(GameWorld? w, string? map, Player? sd, int property)
    {
        bool On(int flag) => w is not null && map is not null && w.MapFlags.On(map, flag);
        var gvg2 = w is not null && map is not null && WoeBattle.FlagGvg2(w, map);
        var vs = w is not null && map is not null && WoeBattle.FlagVs(w, map);
        var duel = sd is not null && PvpState.Of(sd).DuelGroup > 0;
        var bg = On(MapFlags.Battleground);
        uint flags = 0;
        if (On(MapFlags.Pvp) || duel) flags |= 1u << 0; // PARTY: attack cursor on non-party members
        if (bg || gvg2) flags |= 1u << 1; // GUILD
        if (bg || gvg2) flags |= 1u << 2; // SIEGE: emblems over heads
        if (On(MfForceMinEffect) || gvg2) flags |= 1u << 3; // USE_SIMPLE_EFFECT
        if (On(MfNoLockOn) || vs || duel) flags |= 1u << 4; // DISABLE_LOCKON
        if (On(MapFlags.Pvp)) flags |= 1u << 5; // COUNT_PK: the PvP counter
        if (On(MfPartyLock)) flags |= 1u << 6; // NO_PARTY_FORMATION
        if (bg) flags |= 1u << 7; // BATTLEFIELD
        if (On(MfNoCostume)) flags |= 1u << 8; // DISABLE_COSTUMEITEM
        if (!On(MfNoUseCart)) flags |= 1u << 9; // USECART
        if (!On(MfNoSunMoonStarMiracle)) flags |= 1u << 10; // SUNMOONSTAR_MIRACLE
        return new ZcMappropertyR2 { Property = (ushort)property, Flags = flags };
    }

    /// <summary>clif_map_property(sd, property, SELF).</summary>
    public static void SendProperty(Player sd, MapInstance? map, int property) =>
        sd.Send(PropertyPacket(map?.World, map?.Name, sd, property));

    /// <summary>clif_map_property_mapall: everyone on the map, without anyone's duel (bl is BL_NUL).</summary>
    public static void PropertyMapAll(MapInstance map, int property)
    {
        var packet = PropertyPacket(map.World, map.Name, null, property);
        foreach (var p in map.Players.ToList()) p.Send(packet);
    }

    /// <summary>The property clif_parse_LoadEndAck sends for the map the player enters.</summary>
    public static int EnterProperty(MapInstance? map, Player sd)
    {
        if (map?.World is not { } w) return PropertyNothing;
        var f = w.MapFlags;
        if (!IsInvisible(sd) && f.On(map.Name, MapFlags.Pvp)) return PropertyFreePvpZone;
        if (PvpState.Of(sd).DuelGroup != 0) return PropertyFreePvpZone; // set flag, if it's a duel [LuzZza]
        if (f.On(map.Name, MapFlags.GvgDungeon)) return PropertyFreePvpZone; // TODO in rathena: the real packet
        if (WoeBattle.FlagGvg(w, map.Name)) return PropertyAgitZone;
        return PropertyNothing;
    }

    /// <summary>The ZC_MAPPROPERTY_R2 of clif_parse_LoadEndAck (sent by EnterSequence.LoadEnd).</summary>
    public static ZcMappropertyR2 EnterPacket(Player sd)
    {
        var map = sd.Map ?? sd.PendingMap;
        return PropertyPacket(map?.World, map?.Name, sd, EnterProperty(map, sd));
    }

    // ------------------------------------------------------------------ ranking

    private static bool PkMode(MapInstance map) => (map.Data?.Battle.Get("pk_mode", 0) ?? 0) != 0;

    /// <summary>
    /// clif_parse_LoadEndAck: on a PvP map a visible player gets 5 points and the ranking timer (200 ms). Call on the
    /// map queue after the player is on the map.
    /// </summary>
    public static void LoadEnd(MapInstance map, Player sd)
    {
        if (IsInvisible(sd) || map.World is not { } w || !w.MapFlags.On(map.Name, MapFlags.Pvp) || PkMode(map)) return;
        var st = PvpState.Of(sd);
        if (!w.MapFlags.On(map.Name, MfPvpNoCalcRank)) StartTimer(map, sd, 200);
        st.Rank = 0;
        st.LastUsers = 0;
        st.Point = 5;
        st.Won = 0;
        st.Lost = 0;
    }

    /// <summary>
    /// ACMD_FUNC(hide) (atcommand.cpp:1137-1159): showing again on a PvP map (not pk_mode, not pvp_nocalcrank) registers
    /// the ranking timer (200 ms); hiding there deletes it. users_pvp needs nothing: UsersPvp skips invisible players.
    /// </summary>
    public static void HideChanged(MapInstance map, Player sd, bool hidden)
    {
        if (map.World is not { } w || !w.MapFlags.On(map.Name, MapFlags.Pvp) || w.MapFlags.On(map.Name, MfPvpNoCalcRank)) return;
        var st = PvpState.Of(sd);
        if (!hidden)
        {
            if (!PkMode(map)) StartTimer(map, sd, 200);
        }
        else if (st.Timer is not null)
        {
            st.Timer.Cancel();
            st.Timer = null;
        }
    }

    private static void StartTimer(MapInstance map, Player sd, int delay)
    {
        var st = PvpState.Of(sd);
        st.Timer?.Cancel();
        TimerHandle? handle = null;
        handle = map.Actor.AddTimer(map.Now + delay, _ => RankTimer(map, sd, handle!));
        st.Timer = handle;
    }

    /// <summary>pc_calc_pvprank_timer.</summary>
    private static void RankTimer(MapInstance map, Player sd, TimerHandle handle)
    {
        var st = PvpState.Of(sd);
        if (st.Timer != handle) return;
        st.Timer = null;
        if (sd.Map != map || !sd.OnMap) return;
        if (IsInvisible(sd)) return; // do not calculate the pvp rank for a hidden GM
        if (CalcRank(map, sd) > 0) StartTimer(map, sd, CalcRankInterval);
    }

    /// <summary>pc_calc_pvprank: 1 + the players with more points; ZC_NOTIFY_RANKING to the area when it changed.</summary>
    public static int CalcRank(MapInstance map, Player sd)
    {
        var st = PvpState.Of(sd);
        var old = st.Rank;
        st.Rank = 1;
        foreach (var p in map.Players)
        {
            if (!p.OnMap || IsInvisible(p) || IsInvisible(sd)) continue; // cannot register pvp rank for hidden GMs
            if (PvpState.Of(p).Point > st.Point) st.Rank++;
        }
        var users = UsersPvp(map);
        if (old != st.Rank || st.LastUsers != users)
            PvpSet(map, sd, st.Rank, st.LastUsers = users, 0);
        return st.Rank;
    }

    /// <summary>clif_pvpset: type 2 to the player only; else the rank (-- when hidden or cloaked) to the area (0) or map (1).</summary>
    public static void PvpSet(MapInstance map, Player sd, int rank, int num, int type)
    {
        if (type == 2)
        {
            sd.Send(new ZcNotifyRanking { Aid = (uint)sd.Id, Ranking = (uint)rank, Total = (uint)num });
            return;
        }
        var shown = (sd.Character.Option & (OptionHide | OptionCloak)) != 0 ? uint.MaxValue : (uint)rank; // On client displays as --
        var packet = new ZcNotifyRanking { Aid = (uint)sd.Id, Ranking = shown, Total = (uint)num };
        if (IsInvisible(sd) || sd.Disguise != 0) sd.Send(packet); // "Causes crashes when a 'mob' with pvp info dies." (clif.cpp:6938-6939)
        else if (type == 0) map.SendArea(sd.X, sd.Y, packet);
        else foreach (var p in map.Players.ToList()) p.Send(packet);
    }

    /// <summary>map_mapflag_pvp_start_sub: the ranking starts for players without a timer; FREEPVPZONE.</summary>
    private static void StartSub(MapInstance map, Player sd)
    {
        var st = PvpState.Of(sd);
        if (st.Timer is null)
        {
            StartTimer(map, sd, 200);
            st.Rank = 0;
            st.LastUsers = 0;
            st.Point = 5;
            st.Won = 0;
            st.Lost = 0;
        }
        SendProperty(sd, map, PropertyFreePvpZone);
    }

    /// <summary>map_mapflag_pvp_stop_sub: the counter goes away and the timer stops.</summary>
    private static void StopSub(MapInstance map, Player sd)
    {
        PvpSet(map, sd, 0, 0, 2);
        var st = PvpState.Of(sd);
        st.Timer?.Cancel();
        st.Timer = null;
    }

    /// <summary>unit_remove_map_ for a player: the ranking timer stops (rank 0) and the duel ends (Battle/Duels.cs).</summary>
    public static void OnRemovedFromMap(MapInstance map, Player sd)
    {
        var st = PvpState.Of(sd);
        if (st.Timer is not null)
        {
            st.Timer.Cancel();
            st.Timer = null;
            st.Rank = 0;
        }
        if (st.DuelGroup > 0) map.World?.Duels.Leave(st.DuelGroup, sd);
    }

    // ------------------------------------------------------------------ map_setmapflag side effects

    /// <summary>
    /// map_setmapflag_sub for the flags with side effects. Call after the value was stored, on any thread; the
    /// players of the map are visited on its queue. Returns the flags it switched off (GvG and PvP exclude each other).
    /// </summary>
    public static List<int> FlagChanged(GameWorld world, string mapName, int flag, bool status)
    {
        var off = new List<int>();
        var f = world.MapFlags;
        void Clear(int other)
        {
            if (!f.On(mapName, other)) return;
            f.Values.TryRemove((Key(mapName), other), out _);
            off.Add(other);
        }
        var name = GameWorld.MapName(mapName);
        var map = world.LoadedMaps.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)); // only maps with players on them need the side effects
        switch (flag)
        {
            case MapFlags.Pvp:
                if (!status)
                {
                    OnMap(map, m =>
                    {
                        PropertyMapAll(m, PropertyNothing);
                        foreach (var p in m.Players.ToList()) StopSub(m, p);
                        foreach (var u in m.Units.ToList()) if (u is Player or Mob or Companion or Npc) Combat.StopAttack(m, u);
                    });
                }
                else
                {
                    if ((world.Data.Battle.Get("pk_mode", 0)) == 0)
                        OnMap(map, m =>
                        {
                            PropertyMapAll(m, PropertyFreePvpZone);
                            foreach (var p in m.Players.ToList()) StartSub(m, p);
                        });
                    Clear(MapFlags.Gvg);
                    Clear(MapFlags.GvgTe);
                    Clear(MapFlags.GvgDungeon);
                    Clear(MapFlags.GvgCastle);
                    Clear(MapFlags.GvgTeCastle);
                    Clear(MapFlags.Battleground);
                }
                break;
            case MapFlags.Gvg:
            case MapFlags.GvgTe:
                if (!status)
                    OnMap(map, m =>
                    {
                        PropertyMapAll(m, PropertyNothing);
                        foreach (var u in m.Units.ToList()) if (u is Player or Mob or Companion or Npc) Combat.StopAttack(m, u);
                    });
                else
                {
                    OnMap(map, m => PropertyMapAll(m, PropertyAgitZone));
                    Clear(MapFlags.Pvp);
                    Clear(MapFlags.Battleground);
                }
                break;
            case MapFlags.GvgCastle:
            case MapFlags.GvgTeCastle:
                if (status)
                {
                    Clear(flag == MapFlags.GvgCastle ? MapFlags.GvgTeCastle : MapFlags.GvgCastle);
                    Clear(MapFlags.Pvp);
                }
                break;
            case MapFlags.Battleground:
                if (status)
                {
                    Clear(MapFlags.Pvp);
                    Clear(MapFlags.Gvg);
                    Clear(MapFlags.GvgTe);
                    Clear(MapFlags.GvgDungeon);
                    Clear(MapFlags.GvgCastle);
                    Clear(MapFlags.GvgTeCastle);
                }
                break;
            case MfPvpNightmareDrop:
                if (!status) DropListOf(f).TryRemove(Key(mapName), out _);
                break;
        }
        return off;
    }

    /// <summary>
    /// The side effects run on the map's actor. Off every actor (a GM command from the session) the caller waits for them,
    /// like map_setmapflag before clif_displaymessage in ACMD_FUNC(pvpon) (atcommand.cpp:1880-1893): live batch 27 had
    /// "PvP: On." before the ZC_MAPPROPERTY_R2 lines. From another map's actor it is posted (no cross-actor wait).
    /// </summary>
    private static void OnMap(MapInstance? map, Action<MapInstance> job)
    {
        if (map is null) return;
        if (map.Actor.IsCurrent) job(map);
        else if (!MapActor.InAnyActor && map.Actor.IsRunning) map.Actor.Ask(() => { job(map); return 0; }).GetAwaiter().GetResult();
        else map.Actor.Post(() => job(map));
    }

    // ------------------------------------------------------------------ nightmare drop

    private static ConcurrentDictionary<string, List<NightmareDrop>> DropListOf(MapFlags f) =>
        DropLists.GetValue(f, _ => new ConcurrentDictionary<string, List<NightmareDrop>>());

    /// <summary>mapdata->drop_list.</summary>
    public static IReadOnlyList<NightmareDrop> NightmareDrops(MapFlags f, string map)
    {
        if (!DropListOf(f).TryGetValue(Key(map), out var list)) return [];
        lock (list) return list.ToList();
    }

    /// <summary>
    /// npc_parse_mapflag pvp_nightmaredrop + map_setmapflag_sub: "&lt;item id|random&gt;,&lt;inventory|equip|all&gt;,&lt;per&gt;".
    /// Returns the warning for a bad line, null when added (or nothing to add).
    /// </summary>
    public static string? AddNightmareDrop(MapFlags f, ItemDb items, string map, string w4, bool state)
    {
        var parts = w4.Split(',');
        if (parts.Length < 3 || parts[0].Length == 0 || parts[1].Length == 0 || !TryAtoi(parts[2], out var per))
        {
            if (!state)
            {
                f.Values.TryRemove((Key(map), MfPvpNightmareDrop), out _);
                DropListOf(f).TryRemove(Key(map), out _);
            }
            return null;
        }
        int id;
        if (parts[0].Equals("random", StringComparison.OrdinalIgnoreCase)) id = -1;
        else if (items.Get(id = (int)Strtol(parts[0])) is null)
            return $"npc_parse_mapflag: Invalid item ID '{id}' supplied for mapflag 'pvp_nightmaredrop', removing.";
        var type = parts[1].ToLowerInvariant() switch
        {
            "inventory" => NightmareDropType.Inventory,
            "equip" => NightmareDropType.Equip,
            "all" => NightmareDropType.All,
            _ => NightmareDropType.None,
        };
        if (id == 0) return null;
        var list = DropListOf(f).GetOrAdd(Key(map), _ => []);
        lock (list)
        {
            if (list.Count == MaxDropPerMap)
                return $"map_setmapflag: Reached the maximum number of drop list items for mapflag pvp_nightmaredrop on {map}. Skipping.";
            list.Add(new NightmareDrop(id, type, per));
        }
        f.Values[(Key(map), MfPvpNightmareDrop)] = 1;
        return null;
    }

    private static bool TryAtoi(string s, out int v)
    {
        s = s.Trim();
        var i = 0;
        var neg = false;
        if (i < s.Length && s[i] is '+' or '-') { neg = s[i] == '-'; i++; }
        var start = i;
        long n = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i])) n = Math.Min(n * 10 + (s[i++] - '0'), int.MaxValue);
        v = (int)(neg ? -n : n);
        return i > start;
    }

    private static long Strtol(string s) => TryAtoi(s, out var v) ? v : 0;

    private static bool Matches(InventoryItem it, NightmareDropType type) =>
        (type.HasFlag(NightmareDropType.Inventory) && it.Equip == 0) || (type.HasFlag(NightmareDropType.Equip) && it.Equip != 0) || type == NightmareDropType.All;

    /// <summary>pc_dead's MF_PVP_NIGHTMAREDROP: each drop entry may throw one item on the floor.</summary>
    public static void NightmareDropOnDeath(MapInstance map, Player sd, GameData data)
    {
        if (map.World is not { } w || !w.MapFlags.On(map.Name, MfPvpNightmareDrop)) return;
        var rnd = map.Random;
        foreach (var e in NightmareDrops(w.MapFlags, map.Name))
        {
            if (e.ItemId == 0) continue;
            if (e.ItemId == -1)
            {
                var candidates = sd.Inventory.Where(it => it.NameId != 0 && FloorItems.CanDrop(sd, it, data) && Matches(it, e.Type))
                    .OrderBy(it => it.Index).ToList();
                if (candidates.Count > 0 && rnd.Next(10000) < e.Per)
                {
                    var it = candidates[rnd.Next(candidates.Count)];
                    if (it.Equip != 0) InventoryOps.Unequip(sd, data, it); // pc_unequipitem(sd, n, 3)
                    DropItem(map, sd, data, it, 1);
                }
            }
            else
            {
                foreach (var it in sd.Inventory.OrderBy(i => i.Index).ToList())
                {
                    if (it.NameId == e.ItemId && FloorItems.CanDrop(sd, it, data) && rnd.Next(10000) < e.Per && Matches(it, e.Type))
                    {
                        if (it.Equip != 0) InventoryOps.Unequip(sd, data, it);
                        DropItem(map, sd, data, it, 1);
                        break;
                    }
                }
            }
        }
    }

    /// <summary>pc_dropitem (the dead player's: no HP check, which belongs to clif_parse_DropItem).</summary>
    private static bool DropItem(MapInstance map, Player sd, GameData data, InventoryItem it, int amount)
    {
        if (it.Index < 0 || it.Index >= InventoryOps.MaxInventory || amount <= 0) return false;
        if (it.NameId == 0 || it.Amount <= 0 || it.Amount < amount || Trade.IsTrading(sd) || Vending.IsOpen(sd) || data.Items.Get(it.NameId) is null) return false;
        if (it.EquipSwitch != 0) return false;
        if (map.World?.MapFlags.On(map.Name, MfNoDrop) == true)
        {
            Cart.Display(sd, data.Msg(271)); // You can't drop items in this map
            return false;
        }
        if (!FloorItems.CanDrop(sd, it, data))
        {
            Cart.Display(sd, data.Msg(263));
            return false;
        }
        var type = data.Battle.Get("item_stacking", 1) != 0 ? 0 : BlType.Item;
        if (FloorItems.Add(map, data, it, amount, sd.X, sd.Y, 0, 0, 0, 2 | 4, null, false, null, type, new MapBattleRandom(map.Random)) is null) return false;
        var index = it.Index;
        InventoryOps.Delete(sd, data, index, amount, reason: 1, notify: false);
        sd.Send(new ZcItemThrowAck { Index = (ushort)(index + 2), Count = (ushort)amount }); // clif_dropitem
        return true;
    }

    // ------------------------------------------------------------------ death

    /// <summary>
    /// pc_dead's PvP part (after the basics in Combat.PcDead): the nightmare drop, the duel auto-leave, PvP points
    /// and the self-respawn of a player out of points or killed on a GvG map (or a battleground with a cemetery).
    /// </summary>
    public static void Dead(MapInstance map, Player sd, Unit? src)
    {
        if (map.Data is not { } data || map.World is not { } w) return;
        NightmareDropOnDeath(map, sd, data); // works when PvP isn't enabled and during pk mode
        var st = PvpState.Of(sd);
        if (data.Battle.Get("duel_autoleave_when_die", 1) != 0) // Leave duel if you die [LuzZza]
        {
            if (st.DuelGroup > 0) w.Duels.Leave(st.DuelGroup, sd);
            if (st.DuelInvite > 0) w.Duels.Reject(st.DuelInvite, sd);
        }
        var f = w.MapFlags;
        if (!PkMode(map) && f.On(map.Name, MapFlags.Pvp) && !f.On(map.Name, MfPvpNoCalcRank))
        {
            st.Point -= 5;
            st.Lost++;
            if (src is Player ssd)
            {
                var ss = PvpState.Of(ssd);
                ss.Point++;
                ss.Won++;
            }
            if (st.Point < 0)
            {
                RespawnLater(map, sd);
                return;
            }
        }
        if (WoeBattle.FlagGvg2(w, map.Name))
        {
            RespawnLater(map, sd);
            return;
        }
        if (w.Battlegrounds.HasCemetery(sd)) RespawnLater(map, sd); // Respawn by BG
    }

    /// <summary>sd->respawn_tid = add_timer(tick + 1000, pc_respawn_timer).</summary>
    private static void RespawnLater(MapInstance map, Player sd)
    {
        var st = PvpState.Of(sd);
        st.RespawnPending = true;
        map.Actor.AddTimer(map.Now + 1000, _ =>
        {
            st.RespawnPending = false;
            st.Point = 0;
            if (sd.Map == map) Respawn(map, sd);
        });
    }

    /// <summary>
    /// pc_respawn(sd, CLR_OUTSIGHT): a battleground member revives there, else stand up with the restart HP / SP and go to
    /// the save point; ZC_RESURRECTION when the warp fails. Map queue.
    /// </summary>
    public static void Respawn(MapInstance map, Player sd)
    {
        if (!sd.IsDead) return; // not applicable
        if (map.World is not { } w) return;
        if (w.Battlegrounds.MemberRespawn(map, sd)) return; // member revived by battleground
        if (!Combat.PrepareRespawn(map, sd)) return;
        var c = sd.Character;
        _ = w.WarpAsync(sd, c.SaveMap, c.SaveX, c.SaveY, clrtype: VanishType.OutOfSight).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || !t.Result) map.Actor.Post(() => { if (sd.Map == map) Combat.Resurrection(map, sd); });
        }, TaskScheduler.Default);
    }
}
