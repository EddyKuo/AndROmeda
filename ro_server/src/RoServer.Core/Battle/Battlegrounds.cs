// Battleground teams: creating a team, joining and leaving it, its cemetery respawn, warps, the team chat and minimap
// dots, the score board of a battleground map, team monsters and the battleground damage rules.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/battleground.cpp:442-457 bg_getavailablesd, 463-481 bg_team_delete, 489-501 bg_team_warp,
//    507-515 bg_send_dot_remove, 523-561 bg_team_join, 569-623 bg_team_leave, 630-649 bg_member_respawn,
//    659-678 bg_create, 686-721 bg_team_get_id, 729-741 bg_send_message, 748-778 bg_send_xy_timer(_sub),
//    970-991 bg_queue_reservation (bg_reserve / bg_unbook)
//  - src/map/battleground.hpp:17-41 (MAX_BG_MEMBERS, s_battleground_member_data, s_battleground_data, s_battleground_team)
//  - src/map/mob.cpp:941-981 mob_spawn_bg
//  - src/map/battle.cpp:2075-2093 battle_can_hit_bg_target, 2108-2135 battle_calc_bg_damage
//  - src/map/clif.cpp:690-710 (clif_send BG / BG_WOS / BG_SAMEMAP(_WOS) / BG_AREA(_WOS)), 18420-18451 clif_bg_hp,
//    18456-18484 clif_bg_xy / clif_bg_xy_remove, 18488-18509 clif_bg_message, 18524-18554 clif_bg_updatescore(_single),
//    18558-18578 clif_sendbgemblem_area / _single, 6908-6915 clif_map_type
//  - src/map/status.cpp:1779-1784 (status_damage: the team's death event)
// Teams are world state (members may stand on several maps); the table is guarded by a lock, readers get copies taken
// under it (Team, BattlegroundTeamView), packets to members go straight to their client and warps are posted, never
// waited for from another map's actor (Wave 0 P0-6 / P0-7). sd->bg_id and md->bg_id
// are kept in weak tables so Player / Mob need no field. Scores are per map (mapdata->bgscore_lion / _eagle).
// The queue system (bg_queue_*) and the deserter status are in BattlegroundQueue.cs.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

/// <summary>s_battleground_member_data.</summary>
public sealed class BattlegroundMember(Player sd)
{
    public Player Sd { get; } = sd;
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>entry_point: where a queued player entered from (map "" for none).</summary>
    public string EntryMap { get; set; } = "";
    public int EntryX { get; set; }
    public int EntryY { get; set; }
}

/// <summary>s_battleground_data.</summary>
public sealed class BattlegroundTeam
{
    public int Id { get; init; }
    public List<BattlegroundMember> Members { get; } = [];
    /// <summary>cemetery: respawn point of members who die; map "" when respawn is not handled by the core.</summary>
    public string CemeteryMap { get; set; } = "";
    public int CemeteryX { get; set; }
    public int CemeteryY { get; set; }
    public string LogoutEvent { get; set; } = "";
    public string DieEvent { get; set; } = "";
    public string ActiveEvent { get; set; } = "";
}

/// <summary>A team as it was when read (Battlegrounds.Team): the cemetery, the events and the members' unit ids.</summary>
public sealed record BattlegroundTeamView(int Id, string CemeteryMap, int CemeteryX, int CemeteryY, string LogoutEvent, string DieEvent,
    string ActiveEvent, IReadOnlyList<int> MemberIds);

public sealed class Battlegrounds(GameWorld world)
{
    public const int MaxBgMembers = BattlegroundDb.MaxBgMembers;
    /// <summary>MAPTYPE_BATTLEFIELD (clif.hpp e_map_type).</summary>
    public const int MapTypeBattlefield = 19;

    private readonly object _lock = new();
    private readonly Dictionary<int, BattlegroundTeam> _teams = new();
    private readonly Dictionary<string, (int Lion, int Eagle)> _scores = new(StringComparer.OrdinalIgnoreCase);

    private sealed class Box { public int Value; }
    private static readonly ConditionalWeakTable<Player, Box> PlayerBg = new();
    private static readonly ConditionalWeakTable<Mob, Box> MobBg = new();

    /// <summary>Where warnings of the battleground and waiting room code go (ShowWarning / ShowError); the host logs them.</summary>
    public Action<string>? Warn { get; set; }

    /// <summary>Called when a leaving player gets the deserter status (sc_start SC_ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT): player, seconds.</summary>
    public Action<Player, int>? DeserterApplied { get; set; }

    private BattlegroundQueues? _queues;
    /// <summary>bg_queues: the battleground queue system (BattlegroundQueue.cs).</summary>
    public BattlegroundQueues Queues => LazyInitializer.EnsureInitialized(ref _queues, () => new BattlegroundQueues(world, this));

    /// <summary>sd->bg_id.</summary>
    public static int BgIdOf(Player sd) => PlayerBg.TryGetValue(sd, out var b) ? b.Value : 0;
    private static void SetBgId(Player sd, int id) => PlayerBg.GetValue(sd, _ => new Box()).Value = id;

    /// <summary>md->bg_id.</summary>
    public static int BgIdOf(Mob md) => MobBg.TryGetValue(md, out var b) ? b.Value : 0;
    public static void SetBgId(Mob md, int id) => MobBg.GetValue(md, _ => new Box()).Value = id;

    public BattlegroundTeamView? Team(int bgId)
    {
        lock (_lock)
            return _teams.TryGetValue(bgId, out var t)
                ? new(t.Id, t.CemeteryMap, t.CemeteryX, t.CemeteryY, t.LogoutEvent, t.DieEvent, t.ActiveEvent, [.. t.Members.Select(m => m.Sd.Id)])
                : null;
    }

    public bool Exists(int bgId) { lock (_lock) return _teams.ContainsKey(bgId); }

    /// <summary>bg_team_get_id: players, pets, homunculi and mercenaries (their master's), monsters (an AI monster's master's, else its own).</summary>
    public static int TeamOf(Unit? u) => u switch
    {
        Player p => BgIdOf(p),
        Pet pet => pet.Master is { } m ? BgIdOf(m) : 0,
        Companion c => c.Owner is { } o ? BgIdOf(o) : 0,
        Mob md => BgIdOf(md),
        _ => 0,
    };

    // ------------------------------------------------------------------ teams

    /// <summary>bg_create: the lowest free id; the cemetery is the map ("" for none) and the team's respawn point.</summary>
    public int Create(string cemeteryMap, BattlegroundTeamInfo team)
    {
        lock (_lock)
        {
            var id = 1;
            while (_teams.ContainsKey(id)) id++;
            _teams[id] = new BattlegroundTeam
            {
                Id = id,
                CemeteryMap = cemeteryMap,
                CemeteryX = team.WarpX,
                CemeteryY = team.WarpY,
                LogoutEvent = team.QuitEvent,
                DieEvent = team.DeathEvent,
                ActiveEvent = team.ActiveEvent,
            };
            return id;
        }
    }

    /// <summary>bg_team_join: the player joins (not when already in a team or the team is full).</summary>
    public bool Join(int bgId, Player sd, bool isQueue)
    {
        List<Player> others;
        lock (_lock)
        {
            if (BgIdOf(sd) != 0) return false;
            if (!_teams.TryGetValue(bgId, out var team)) return false;
            if (team.Members.Count == MaxBgMembers) return false; // No free slots
            SetBgId(sd, bgId);
            var member = new BattlegroundMember(sd) { X = sd.X, Y = sd.Y };
            if (isQueue && sd.Map is { } m) // Save the location from where the person entered the battleground
                (member.EntryMap, member.EntryX, member.EntryY) = (m.Name, sd.X, sd.Y);
            team.Members.Add(member);
            others = team.Members.Where(x => x.Sd != sd).Select(x => x.Sd).ToList();
        }
        if (sd.Map is { } host && Interlocked.Exchange(ref _xyTimer, 1) == 0) StartXyTimer(host); // do_init_battleground's add_timer_interval, started with the first team
        world.Guilds.DotRemove(sd); // guild_send_dot_remove
        foreach (var pl in others) // clif_hpmeter_single
            sd.Send(new ZcNotifyHpToGroupm { Aid = (uint)pl.AccountId, Hp = pl.Character.Hp, Maxhp = pl.Character.MaxHp });
        SendHp(sd);
        SendXy(sd);
        return true;
    }

    /// <summary>
    /// bg_team_leave: the player leaves (quit = closed the client). Returns the members left, -1 when not in a team.
    /// With the queue system on (feature.bgqueue) the player goes back to the entry point or the save point.
    /// </summary>
    public int Leave(Player sd, bool quit, bool deserter) => Leave(sd, quit, deserter, warpOut: true);

    /// <summary>
    /// map_quit: bg_team_leave(sd, true, true) (map.cpp:2253-2254), on the player's map actor before the removal. With
    /// the queue system rathena's bg_team_leave runs pc_setpos(entry point or save point, CLR_TELEPORT) for a quitting
    /// player too (battleground.cpp:584-590): the area sees a teleport, pc_makesavestatus saves that point, and the
    /// deserter status started afterwards is saved with the character. Returns the map whose point is to be saved (the
    /// player is off <paramref name="m"/> then), or null when the player stays where they are (not in a team, or no
    /// queue system). Live batch 41.
    /// </summary>
    // Ported from rathena src/map/battleground.cpp:569-626 bg_team_leave (commit 1c33058), GPL-3.0
    public MapInstance? LeaveOnQuit(MapInstance m, Player sd)
    {
        MapInstance? to = null;
        Leave(sd, quit: true, deserter: true, warpOut: false, detour: (map, x, y) =>
        {
            if (Map(map) is not { } target) return;
            if (sd.Map == m) m.Remove(sd, VanishType.Teleport); // pc_setpos(..., CLR_TELEPORT): unit_remove_map_pc
            sd.X = x;
            sd.Y = y;
            sd.PendingMap = target; // sd->m: the deserter status and the quit's status icons go to the area there (R5-5)
            sd.Character.LastMap = target.Name;
            to = target;
        }, deserterOn: m);
        return to;
    }

    private MapInstance? Map(string name) => world.Map(name);

    private int Leave(Player sd, bool quit, bool deserter, bool warpOut, Action<string, int, int>? detour = null, MapInstance? deserterOn = null)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0) return -1;
        SendDotRemove(sd);
        BattlegroundMember? warp = null;
        int count;
        string logoutEvent;
        List<Player> members;
        lock (_lock)
        {
            SetBgId(sd, 0);
            if (!_teams.TryGetValue(bgId, out var team)) return -1;
            // Warping members out only applies to the Battleground Queue System
            if (world.Data.Battle.Get("feature.bgqueue", 1) != 0)
            {
                var i = team.Members.FindIndex(m => m.Sd == sd);
                if (i >= 0) { warp = team.Members[i]; team.Members.RemoveAt(i); }
            }
            count = team.Members.Count;
            logoutEvent = team.LogoutEvent;
            members = team.Members.Select(m => m.Sd).ToList();
        }
        if (warp is not null && (detour is not null || (!quit && warpOut)))
        {
            var c = sd.Character;
            var (map, x, y) = warp.EntryMap.Length > 0 && !world.MapFlags.On(warp.EntryMap, 2 /* MF_NOSAVE */)
                ? (warp.EntryMap, warp.EntryX, warp.EntryY)
                : (c.SaveMap, (int)c.SaveX, (int)c.SaveY); // Warp to save point if the entry map has no save flag.
            if (detour is not null) detour(map, x, y);
            else world.WarpPost(sd, map, x, y);
        }
        var output = quit ? $"Server: {sd.Character.Name} has quit the game..." : $"Server: {sd.Character.Name} is leaving the battlefield...";
        Message(members, 0, "Server", output);
        if (logoutEvent.Length > 0 && quit) world.RaiseEvent(new GameApi.PlayerNpcEvent(logoutEvent, sd.CharId));
        if (deserter && world.Data.Battlegrounds.Get(bgId) is { } bg) // battleground_db.find(bg_id), as in rathena
        {
            Queues.Deserter(sd, bg.DeserterTime, deserterOn); // sc_start SC_ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT (battleground.cpp:612-617)
            DeserterApplied?.Invoke(sd, bg.DeserterTime);
        }
        return count;
    }

    /// <summary>bg_team_delete: every member's dot goes and their bg_id is cleared.</summary>
    public bool Delete(int bgId)
    {
        List<Player> members;
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return false;
            members = team.Members.Select(m => m.Sd).ToList();
        }
        foreach (var pl in members)
        {
            if (BgIdOf(pl) != 0) SendTo(pl, members, DotRemovePacket(pl), wos: true, sameMap: true, area: false); // bg_send_dot_remove
            SetBgId(pl, 0);
        }
        lock (_lock) _teams.Remove(bgId);
        return true;
    }

    /// <summary>bg_team_warp: every member to the map.</summary>
    public bool Warp(int bgId, string map, int x, int y)
    {
        List<Player> members;
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return false;
            members = team.Members.Select(m => m.Sd).ToList();
        }
        foreach (var pl in members) world.WarpPost(pl, map, x, y); // the members stand on several maps: posted, not waited for
        return true;
    }

    /// <summary>bg_team_setxy: the team's cemetery point.</summary>
    public void SetCemeteryXy(int bgId, int x, int y)
    {
        lock (_lock)
            if (_teams.TryGetValue(bgId, out var team)) (team.CemeteryX, team.CemeteryY) = (x, y);
    }

    /// <summary>pc_dead: a dead member of a team with a cemetery respawns there by the core (after 1 s).</summary>
    public bool HasCemetery(Player sd)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0) return false;
        lock (_lock) return _teams.TryGetValue(bgId, out var team) && team.CemeteryMap.Length > 0;
    }

    /// <summary>
    /// bg_member_respawn: a dead member goes to the cemetery and revives with 1% HP and full SP. Map queue.
    /// Deviation: the revive comes before the warp (pc_setpos then status_revive in rathena), because the warp here
    /// is asynchronous and the player must not arrive dead.
    /// </summary>
    public bool MemberRespawn(MapInstance map, Player sd)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0 || !sd.IsDead) return false;
        string cm;
        int cx, cy;
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return false;
            if (team.CemeteryMap.Length == 0) return false; // Respawn not handled by Core
            (cm, cx, cy) = (team.CemeteryMap, team.CemeteryX, team.CemeteryY);
        }
        Status.PlayerCommands.Revive(map, sd, 1, 100);
        world.WarpPost(sd, cm, cx, cy);
        return true; // Warped
    }

    /// <summary>status_damage: the team's death event runs for a member who died (npc_event).</summary>
    public void Died(Player sd)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0) return;
        string ev;
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return;
            ev = team.DieEvent;
        }
        if (ev.Length > 0) world.RaiseEvent(new GameApi.PlayerNpcEvent(ev, sd.CharId));
    }

    /// <summary>bg_get_data(bg_id, 0): the member count; 1: their account ids ($@arenamembers).</summary>
    public List<int> MemberIds(int bgId)
    {
        lock (_lock) return _teams.TryGetValue(bgId, out var team) ? team.Members.Select(m => m.Sd.Id).ToList() : [];
    }

    /// <summary>bg_getareausers: members of the team on the map inside the rectangle.</summary>
    public int AreaUsers(int bgId, string mapName, int x0, int y0, int x1, int y1)
    {
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return 0;
            return team.Members.Count(m => string.Equals(m.Sd.Map?.Name, mapName, StringComparison.OrdinalIgnoreCase)
                && m.Sd.X >= x0 && m.Sd.Y >= y0 && m.Sd.X <= x1 && m.Sd.Y <= y1);
        }
    }

    // ------------------------------------------------------------------ packets

    /// <summary>clif_send(BG / BG_WOS / BG_SAMEMAP(_WOS) / BG_AREA(_WOS)) from sd.</summary>
    private void SendTeam(Player sd, IPacket packet, bool wos, bool sameMap, bool area)
    {
        var bgId = BgIdOf(sd);
        if (bgId <= 0) return;
        List<Player> members;
        lock (_lock)
        {
            if (!_teams.TryGetValue(bgId, out var team)) return;
            members = team.Members.Select(m => m.Sd).ToList();
        }
        SendTo(sd, members, packet, wos, sameMap, area);
    }

    private static void SendTo(Player sd, List<Player> members, IPacket packet, bool wos, bool sameMap, bool area)
    {
        var range = AreaSize;
        foreach (var pl in members)
        {
            if (pl.Id == sd.Id && wos) continue;
            // clif_send BG_SAMEMAP / BG_AREA (clif.cpp:701-702): sd->m, which pc_setpos sets before the client loads the
            // map, so a member still loading counts on the new map and no longer on the old one (live batch 43)
            if ((sameMap || area) && (pl.Map ?? pl.PendingMap) != (sd.Map ?? sd.PendingMap)) continue;
            if (area && (Math.Abs(pl.X - sd.X) > range || Math.Abs(pl.Y - sd.Y) > range)) continue;
            if (pl == sd) pl.Send(packet);
            else pl.Client.Send(packet); // another member may be on another map (HeldPackets is its own actor's)
        }
    }

    /// <summary>AREA_SIZE (battle_config.area_size, 14).</summary>
    private static int AreaSize => 14;

    /// <summary>clif_bg_hp: the member's HP to team members around (BG_AREA_WOS).</summary>
    public void SendHp(Player sd)
    {
        var c = sd.Character;
        // max_hp > INT32_MAX cannot happen with int HP; the percentage branch is kept for parity
        SendTeam(sd, new ZcBattlefieldNotifyHp2 { Aid = (uint)sd.AccountId, Hp = c.Hp, MaxHp = c.MaxHp }, wos: true, sameMap: true, area: true);
    }

    private static byte[] Name24(string s) => Social.GuildPackets.B(s.Length > 23 ? s[..23] : s);

    /// <summary>clif_bg_xy: the member's minimap dot to the team on the same map (BG_SAMEMAP_WOS).</summary>
    public void SendXy(Player sd) =>
        SendTeam(sd, new ZcBattlefieldNotifyPosition { Aid = (uint)sd.AccountId, Name = Name24(sd.Character.Name), Job = (ushort)sd.Character.Class, X = (short)sd.X, Y = (short)sd.Y },
            wos: true, sameMap: true, area: false);

    private static ZcBattlefieldNotifyPosition DotRemovePacket(Player sd) =>
        new() { Aid = (uint)sd.AccountId, Name = [], Job = 0, X = -1, Y = -1 }; // an empty name: the encoder pads the 24 bytes (a 24-byte array throws)

    /// <summary>bg_send_dot_remove (clif_bg_xy_remove).</summary>
    public void SendDotRemove(Player sd)
    {
        if (BgIdOf(sd) == 0) return;
        SendTeam(sd, DotRemovePacket(sd), wos: true, sameMap: true, area: false);
    }

    /// <summary>clif_bg_message: ZC_BATTLEFIELD_CHAT to every member (BG), through the first available member.</summary>
    private static void Message(List<Player> members, int srcId, string name, string mes)
    {
        if (members.Count == 0) return;
        var text = mes.Length > 255 ? mes[..255] : mes; // len = zmin(len + 1, CHAT_SIZE_MAX)
        var packet = new ZcBattlefieldChat { Aid = (uint)srcId, Name = Name24(name), Message = Social.GuildPackets.B(text) };
        foreach (var pl in members) pl.Client.Send(packet); // members on any map
    }

    /// <summary>bg_send_message: the member's chat (CZ_BATTLEFIELD_CHAT, or guild chat while in a team) to the team.</summary>
    public bool SendMessage(Player sd, string output)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0) return false;
        List<Player>? members = null;
        lock (_lock)
            if (_teams.TryGetValue(bgId, out var team)) members = team.Members.Select(m => m.Sd).ToList();
        if (members is not null) Message(members, sd.Id, sd.Character.Name, output);
        return true;
    }

    /// <summary>bg_send_xy_timer (every bg_update_interval ms): members who moved send their dot.</summary>
    public void SendXyTick()
    {
        List<Player> moved = [];
        lock (_lock)
        {
            foreach (var team in _teams.Values)
                foreach (var m in team.Members)
                {
                    if (m.Sd.X == m.X && m.Sd.Y == m.Y) continue; // xy update
                    (m.X, m.Y) = (m.Sd.X, m.Sd.Y);
                    moved.Add(m.Sd);
                }
        }
        foreach (var sd in moved) SendXy(sd);
    }

    private int _xyTimer;

    /// <summary>Starts bg_send_xy_timer on a timer of the given map actor (add_timer_interval, bg_update_interval).</summary>
    public void StartXyTimer(MapInstance host)
    {
        var interval = Math.Max(1, world.Data.Battle.Get("bg_update_interval", 1000));
        void Tick(long now)
        {
            SendXyTick();
            host.Actor.AddTimer(now + interval, Tick);
        }
        // Posted onto the host map's queue when called from elsewhere (a script on the npc-events actor, the Game API)
        if (host.Actor.IsCurrent) host.Actor.AddTimer(host.Now + interval, Tick);
        else host.Actor.Post(() => host.Actor.AddTimer(host.Now + interval, Tick));
    }

    // ------------------------------------------------------------------ scores and the map

    /// <summary>mapdata->bgscore_lion / bgscore_eagle.</summary>
    public (int Lion, int Eagle) Score(string map) { lock (_lock) return _scores.GetValueOrDefault(map); }

    /// <summary>bg_updatescore: sets the map's score and sends it to everyone on it (clif_bg_updatescore, ALL_SAMEMAP).</summary>
    public void UpdateScore(string mapName, int lion, int eagle)
    {
        var map = world.Map(mapName);
        if (map is null) return;
        lock (_lock) _scores[map.Name] = (lion, eagle);
        var packet = new ZcBattlefieldNotifyPoint { PointCampA = (short)lion, PointCampB = (short)eagle };
        map.Actor.Post(() => { foreach (var p in map.Players) p.Send(packet); });
    }

    /// <summary>
    /// clif_parse_LoadEndAck on a battleground map: MAPTYPE_BATTLEFIELD, and with the mapflag value 2 the score
    /// (clif_bg_updatescore_single). Also clif_bg_hp for a member (clif.cpp:10825). Map queue.
    /// </summary>
    public void LoadEnd(MapInstance map, Player sd)
    {
        if (BgIdOf(sd) != 0) SendHp(sd);
    }

    /// <summary>
    /// The sd->state.changemap part of clif_parse_LoadEndAck (clif.cpp:11070-11075), after clif_reputation_list:
    /// MAPTYPE_BATTLEFIELD and, on a flag 2 map, the score. Only on a map change (live batch 44, bgw).
    /// </summary>
    public void ChangeMap(MapInstance map, Player sd)
    {
        var flag = world.MapFlags.Get(map.Name, MapFlags.Battleground);
        if (flag == 0) return;
        sd.Send(new ZcNotifyMapproperty2 { Type = MapTypeBattlefield }); // Battleground Mode
        if (flag == 2)
        {
            var (lion, eagle) = Score(map.Name);
            sd.Send(new ZcBattlefieldNotifyPoint { PointCampA = (short)lion, PointCampB = (short)eagle });
        }
    }

    /// <summary>clif_sendbgemblem_area / _single: a member's camp on a battleground map.</summary>
    /// <param name="on">The map to check instead of sd.Map (a player still loading it).</param>
    public IPacket? EmblemPacket(Player sd, MapInstance? on = null)
    {
        var bgId = BgIdOf(sd);
        if (bgId == 0 || (on ?? sd.Map) is not { } m || !world.MapFlags.On(m.Name, MapFlags.Battleground)) return null;
        return new ZcBattlefieldNotifyCampinfo { Aid = (uint)sd.Id, Name = Name24(sd.Character.Name), Camp = (ushort)bgId };
    }

    /// <summary>
    /// pc_setpos (pc.cpp:6980-6981): a member moving to a map that is not a battleground leaves the team (deserter).
    /// With the queue system bg_team_leave starts a second pc_setpos (entry point, or the save point) inside the first
    /// one: the client gets ZC_NPCACK_MAPMOVE to that point, then the outer pc_setpos finds the player off the map and
    /// tags a rewarp (pc.cpp:7115-7120), so the real destination follows after LoadEnd (clif.cpp:10761-10765).
    /// <paramref name="detour"/> sends that first map move; returns whether it did (the caller then sets the rewarp
    /// and does not send its own). Live batch 41.
    /// </summary>
    /// <param name="from">The map the player just left, whose actor runs now: the deserter status starts there at once, so the
    /// player gets it before the warp's "Warped." as on rathena (sc_start inside pc_setpos).</param>
    public bool MapChanged(Player sd, string newMap, Action<string, int, int>? detour = null, MapInstance? from = null)
    {
        if (BgIdOf(sd) == 0 || world.MapFlags.On(newMap, MapFlags.Battleground)) return false;
        var sent = false;
        Leave(sd, false, true, warpOut: false, detour is null ? null : (m, x, y) => { detour(m, x, y); sent = true; }, from);
        return sent;
    }

    // ------------------------------------------------------------------ reservation (queue maps)

    /// <summary>bg_queue_reservation: marks a battleground map reserved (bg_reserve) or free (bg_unbook).</summary>
    public bool Reservation(string name, bool state, bool ended)
    {
        foreach (var bg in world.Data.Battlegrounds.All)
            foreach (var map in bg.Maps)
                if (string.Equals(map.Map, name, StringComparison.OrdinalIgnoreCase) && map.Map.Length > 0)
                {
                    map.IsReserved = state;
                    Queues.OnReservation(map, state, ended); // the queues on this map (BattlegroundQueue.cs)
                    return true;
                }
        return false;
    }

    // ------------------------------------------------------------------ team monsters

    /// <summary>mob_spawn_bg: a monster of the team (it does not attack its team). Returns its id, 0 on failure. Map queue.</summary>
    public int SpawnMob(MapInstance map, int x, int y, string name, int mobId, string ev, int bgId, Action<string>? warn = null, int unitId = 0)
    {
        var bc = world.Data.Battle;
        if (mobId <= 0)
        {
            mobId = world.Data.MobSummon.RandomId(-mobId - 1, MobSummonDb.Rmf.DbRate, 0, map.Random, error: warn);
            if (mobId == 0) return 0;
        }
        if ((x <= 0 || y <= 0) && !Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, bc))
        {
            warn?.Invoke($"mob_spawn_bg: Couldn't locate a spawn cell for guardian class {mobId} (bg_id {bgId}) at map {map.Name}");
            return 0;
        }
        if (world.Data.Mobs.Get(mobId) is not { } mob) return 0; // mob_parse_dataset
        var md = new Mob(unitId != 0 ? unitId : world.NewUnitId(), mob, null, Spawner.ParseName(name, mob), 0, x, y)
        {
            HpBars = bc.Get("monster_hp_bars_info", 1) != 0,
            NpcEvent = ev,
        };
        Spawner.Spawn(map, md);
        SetBgId(md, bgId); // BG Team ID
        _mobMaps[md.Id] = map.Name;
        return md.Id;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> _mobMaps = new();

    /// <summary>The map a bg_monster was spawned on (for bg_monster_set_team without asking every map); null if unknown.</summary>
    public string? MobMap(int unitId) => _mobMaps.TryGetValue(unitId, out var m) ? m : null;

    /// <summary>Forgets a bg_monster's map (MapInstance.Remove: it died or left the map).</summary>
    public void ForgetMob(int unitId) => _mobMaps.TryRemove(unitId, out _);

    // ------------------------------------------------------------------ battle rules

    /// <summary>battle_can_hit_bg_target: team monsters are skill-immune when so flagged and cannot be hit by their own team.</summary>
    public static bool CanHitBgTarget(Unit src, Unit target, int flag)
    {
        if (target.ImmuneAttack) return false;
        if (target is Mob md && BgIdOf(md) is var mbg && mbg != 0)
        {
            if ((md.Mode & MobMode.SkillImmune) != 0 && (flag & BfSkill) != 0) return false; // Skill immunity.
            if (src is Player sd && BgIdOf(sd) == mbg) return false;
        }
        return true;
    }

    /// <summary>battle_calc_bg_damage.</summary>
    public static long CalcBgDamage(Unit src, Unit target, long damage, int skillId, int flag, GameData data)
    {
        if (damage == 0) return 0;
        if (!CanHitBgTarget(src, target, flag)) return 0;
        if (skillId != 0 && (data.Skills.Get(skillId)?.Inf2.Contains("IgnoreBgReduction") ?? false)) return damage; // skill that ignore bg map reduction
        var bc = data.Battle;
        if ((flag & BfSkill) != 0)
        {
            // Skills get a different reduction than non-skills.
            if ((flag & BfWeapon) != 0) damage = damage * bc.Get("bg_weapon_attack_damage_rate", 60) / 100;
            if ((flag & BfMagic) != 0) damage = damage * bc.Get("bg_magic_attack_damage_rate", 60) / 100;
            if ((flag & BfMisc) != 0) damage = damage * bc.Get("bg_misc_attack_damage_rate", 60) / 100;
        }
        else
        {
            // Normal attacks get reductions based on range.
            if ((flag & BfShort) != 0) damage = damage * bc.Get("bg_short_attack_damage_rate", 80) / 100;
            if ((flag & BfLong) != 0) damage = damage * bc.Get("bg_long_attack_damage_rate", 80) / 100;
        }
        return Math.Max(damage, 1); // min 1 damage
    }
}
