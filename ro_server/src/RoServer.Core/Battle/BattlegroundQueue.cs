// The battleground queue system (feature.bgqueue): applying alone, as a party or as a guild, the lobby window, the
// start of a battleground from a full queue, joining one that is already running, leaving the queue, and the
// apply-delay / deserter statuses that keep a player out of the queue.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/battleground.cpp:787-862 bg_on_ready_loopback / _expire / _start, 869-881 bg_player_is_in_bg_map,
//    889-916 bg_queue_check_status, 924-962 bg_queue_check_joinable, 970-991 bg_queue_reservation (the queue part),
//    999-1145 bg_queue_join_solo / _party / _guild, 1154-1228 bg_queue_join_multi, 1236-1275 bg_queue_clear,
//    1284-1336 bg_queue_leave(_sub), 1344-1381 bg_queue_on_ready, 1389-1444 bg_join_active, 1452-1495 bg_mapflag_check,
//    1502-1531 bg_queue_on_accept_invite, 1538-1572 bg_queue_start_battleground, 1583-1612 bg_queue_create / do_init
//  - src/map/battleground.cpp:612-617 (bg_team_leave: the deserter status)
//  - src/map/battleground.hpp:52-104 (e_queue_state, s_battleground_queue, e_bg_queue_apply_ack)
//  - src/map/pc.cpp:777-816 pc_on_expire_active, pc_set_bg_queue_timer, pc_delete_bg_queue_timer
//  - src/map/clif.cpp:18581-18771 (the 0x8d7.. queue packets and their handlers)
//  - src/map/map.cpp:2256-2257 (map_quit: bg_queue_leave(sd, false))
// Threading: the queues are world state guarded by one lock. Work starts on the requesting player's map actor; the
// queue timers (expire, start delay, requeue) run on that actor. Status changes of another player are posted to that
// player's map actor; when a party or guild applies, each member's own checks run on the member's actor, after the
// leader's (rathena checks them in the same loop).
// Differences: bg_join_active takes the team ids the queue made when it started instead of reading the mapreg
// variables (team1.bg_id_var) back: the variables live on the script runtime's actor. The variables are still set
// and the start event still runs (GameApi BattlegroundQueueStarted).
// Not in rathena: s_battleground_member_data.afk is declared (battleground.hpp:22) but never read or set, so there is
// no AFK check to port.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Battle;

/// <summary>e_queue_state.</summary>
public enum BgQueueState { Setup = 0, SetupDelay, Active, Ended }

/// <summary>e_bg_queue_apply_ack.</summary>
public enum BgApplyAck : byte
{
    None = 0, Accept, QueueFinished, InvalidName, InvalidApp, PlayerCount, PlayerLevel, Duplicate, Reconnect, PartyGuildLeader, PlayerClass,
}

/// <summary>s_battleground_queue.</summary>
public sealed class BattlegroundQueue
{
    public int QueueId { get; init; }
    /// <summary>Battleground type id (battleground_db).</summary>
    public int Id { get; init; }
    public List<Player> TeamA { get; } = [];
    public List<Player> TeamB { get; } = [];
    public int RequiredPlayers { get; init; }
    public int AcceptedPlayers { get; set; }
    public BgQueueState State { get; set; }
    internal TimerHandle? TidExpire, TidStart, TidRequeue;
    public BattlegroundMap? Map { get; set; }
    /// <summary>The team ids made at the start (mapreg team1 / team2 bg_id_var).</summary>
    public int Team1Id { get; set; }
    public int Team2Id { get; set; }
}

public sealed class BattlegroundQueues(GameWorld world, Battlegrounds bgs)
{

    private readonly object _lock = new();
    private List<BattlegroundQueue>? _queues;
    private int _queueCount = 1;

    private sealed class State
    {
        public int QueueId;
        public TimerHandle? Active; // tid_queue_active
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    /// <summary>sd->bg_queue_id.</summary>
    public static int QueueIdOf(Player sd) => States.TryGetValue(sd, out var s) ? s.QueueId : 0;
    private static void SetQueueId(Player sd, int id) => States.GetValue(sd, _ => new State()).QueueId = id;

    private bool Enabled => world.Data.Battle.Get("feature.bgqueue", 1) != 0;

    /// <summary>bg_queues; made on first use (do_init_battleground: one queue per battleground type).</summary>
    private List<BattlegroundQueue> Queues
    {
        get
        {
            if (_queues is not null) return _queues;
            _queues = [];
            if (Enabled)
                foreach (var bg in world.Data.Battlegrounds.All)
                    _queues.Add(new BattlegroundQueue { QueueId = _queueCount++, Id = bg.Id, RequiredPlayers = bg.RequiredPlayers, State = BgQueueState.Setup });
            return _queues;
        }
    }

    public IReadOnlyList<BattlegroundQueue> All { get { lock (_lock) return [.. Queues]; } }

    /// <summary>bg_search_queue.</summary>
    public BattlegroundQueue? Search(int queueId)
    {
        lock (_lock) return Queues.FirstOrDefault(q => q.QueueId == queueId);
    }

    private string Msg(int id) => world.Data.Msg(id);

    /// <summary>safestrncpy(..., NAME_LENGTH): at most 23 bytes. Not padded: the generated encoder (PacketIo.Text) pads the
    /// 24-byte field itself and refuses a value of 24 bytes or more (a padded array made every queue packet throw).</summary>
    public static byte[] Name24(string s)
    {
        var b = System.Text.Encoding.Latin1.GetBytes(s);
        return b.Length > 23 ? b[..23] : b;
    }

    private static void MessageColor(Player sd, string text) => // clif_messagecolor(sd, LIGHT_GREEN, text, false, SELF)
        sd.Send(new ZcNpcChat { Gid = (uint)sd.Id, Color = ColorLightGreen, Message = System.Text.Encoding.Latin1.GetBytes(text) });

    // ------------------------------------------------------------------ packets (clif.cpp)

    /// <summary>clif_bg_queue_apply_result (ZC_ACK_ENTRY_QUEUE_APPLY).</summary>
    public static void ApplyResult(BgApplyAck result, string name, Player sd) =>
        sd.Send(new ZcAckEntryQueueApply { Result = (byte)result, Name = Name24(name) });

    /// <summary>clif_bg_queue_apply_notify (ZC_NOTIFY_ENTRY_QUEUE_APPLY): the number of players in the queue.</summary>
    public void ApplyNotify(string name, Player sd)
    {
        int count;
        lock (_lock)
        {
            if (Queues.FirstOrDefault(q => q.QueueId == QueueIdOf(sd)) is not { } queue)
            {
                bgs.Warn?.Invoke("clif_bg_queue_apply_notify: Player is not in a battleground queue.");
                return;
            }
            count = queue.TeamA.Count + queue.TeamB.Count;
        }
        sd.Send(new ZcNotifyEntryQueueApply { Name = Name24(name), Rank = count });
    }

    /// <summary>clif_bg_queue_lobby_notify (ZC_NOTIFY_LOBBY_ADMISSION): the battleground name twice.</summary>
    public static void LobbyNotify(string name, Player sd) =>
        sd.Send(new ZcNotifyLobbyAdmission { Name = Name24(name), LobbyName = Name24(name) });

    /// <summary>clif_bg_queue_entry_init (ZC_ENTRY_QUEUE_INIT).</summary>
    public static void EntryInit(Player sd) => sd.Send(new ZcEntryQueueInit());

    /// <summary>clif_parse_bg_queue_apply_request: queue type 1 solo, 2 party, 4 guild. Map queue.</summary>
    public void ApplyRequest(Player sd, int type, string name)
    {
        if (!Enabled) return;
        if (QueueIdOf(sd) > 0)
            ApplyResult(BgApplyAck.Duplicate, name, sd); // Duplicate application warning
        else if (type == 1) JoinSolo(name, sd);
        else if (type == 2) JoinParty(name, sd);
        else if (type == 4) JoinGuild(name, sd);
        else
        {
            bgs.Warn?.Invoke($"clif_parse_bg_queue_apply_request: Received invalid queue type: {type} from player {sd.Character.Name} (AID:{sd.AccountId} CID:{sd.CharId}).");
            ApplyResult(BgApplyAck.InvalidApp, name, sd); // Someone sent an invalid queue type packet
        }
    }

    /// <summary>clif_parse_bg_queue_cancel_request. Map queue.</summary>
    public void CancelRequest(Player sd, string name)
    {
        if (!Enabled) return;
        bool success;
        if (QueueIdOf(sd) > 0)
        {
            // Make the cancel button do nothing if the entry window is open.
            if (Search(QueueIdOf(sd)) is { State: BgQueueState.SetupDelay }) return;
            success = Leave(sd);
        }
        else
        {
            bgs.Warn?.Invoke($"clif_parse_bg_queue_cancel_request: Player trying to request leaving non-existent queue with name: {name} (AID:{sd.AccountId} CID:{sd.CharId}).");
            success = false;
        }
        sd.Send(new ZcAckEntryQueueCancel { Result = (byte)(success ? 1 : 0), Name = Name24(name) });
    }

    /// <summary>clif_parse_bg_queue_lobby_reply: 1 accept, 2 decline. Map queue.</summary>
    public void LobbyReply(Player sd, int result)
    {
        if (QueueIdOf(sd) <= 0) return;
        if (result == 1) OnAcceptInvite(sd); // Accept
        else if (result == 2) // Decline
        {
            Leave(sd);
            EntryInit(sd);
        }
    }

    /// <summary>clif_parse_bg_queue_request_queue_number.</summary>
    public void QueueNumberRequest(Player sd, string name) => ApplyNotify(name, sd);

    // ------------------------------------------------------------------ checks

    /// <summary>bg_player_is_in_bg_map.</summary>
    private bool InBgMap(Player sd)
    {
        var m = (sd.Map ?? sd.PendingMap)?.Name;
        if (m is null) return false;
        foreach (var bg in world.Data.Battlegrounds.All)
            foreach (var it in bg.Maps)
                if (string.Equals(it.Map, m, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>bg_queue_check_status: the apply delay and the deserter status. On sd's map actor.</summary>
    private bool CheckStatus(MapInstance map, Player sd, string name)
    {
        var db = world.Data.StatusChanges;
        if (sd.Sc.Empty) return true;
        if (db.IdOf("ENTRY_QUEUE_APPLY_DELAY") is >= 0 and var delay && sd.Sc.Get(delay) is { } e1) // Exclude any player who's recently left a battleground queue
        {
            var buf = string.Format(CFormat(Msg(339)), (int)((e1.EndTick - map.Now) / 1000));
            ApplyResult(BgApplyAck.None, name, sd);
            MessageColor(sd, buf);
            return false;
        }
        if (db.IdOf("ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT") is >= 0 and var deserter && sd.Sc.Get(deserter) is { } e2) // Exclude any player who's recently deserted a battleground
        {
            var statusTick = (int)((e2.EndTick - map.Now) / 1000);
            var buf = string.Format(CFormat(Msg(338)), statusTick / 60, statusTick % 60);
            ApplyResult(BgApplyAck.None, name, sd);
            MessageColor(sd, buf);
            return false;
        }
        return true;
    }

    /// <summary>The %d of a msg_txt line as {0}, {1}... (sprintf).</summary>
    private static string CFormat(string s)
    {
        var n = 0;
        return System.Text.RegularExpressions.Regex.Replace(s.Replace("{", "{{").Replace("}", "}}"), "%d", _ => "{" + n++ + "}");
    }

    /// <summary>bg_queue_check_joinable. On sd's map actor.</summary>
    public bool CheckJoinable(MapInstance map, BattlegroundType bg, Player sd, string name)
    {
        foreach (var job in bg.JobRestrictions) // Check class requirement
            if (sd.Character.Class == job)
            {
                ApplyResult(BgApplyAck.PlayerClass, name, sd);
                return false;
            }
        if (bg.MinLevel > 0 && sd.Character.BaseLevel < bg.MinLevel) // Check minimum level requirement
        {
            ApplyResult(BgApplyAck.PlayerLevel, name, sd);
            return false;
        }
        if (bg.MaxLevel > 0 && sd.Character.BaseLevel > bg.MaxLevel) // Check maximum level requirement
        {
            ApplyResult(BgApplyAck.PlayerLevel, name, sd);
            return false;
        }
        if (!CheckStatus(map, sd, name)) return false; // Check status blocks
        if (InBgMap(sd)) // Is the player currently in a battleground map? Reject them.
        {
            ApplyResult(BgApplyAck.None, name, sd);
            MessageColor(sd, Msg(337)); // You can't apply to a battleground queue from this map.
            return false;
        }
        if (NowarpCheck && world.MapFlags.On(map.Name, MapFlags.NoWarp)) // Check player's current position for mapflag check
        {
            ApplyResult(BgApplyAck.None, name, sd);
            MessageColor(sd, Msg(337)); // You can't apply to a battleground queue from this map.
            return false;
        }
        return true;
    }

    private bool NowarpCheck => world.Data.Battle.Get("bgqueue_nowarp_mapflag", 0) > 0;

    private bool OnNowarpMap(Player sd) => (sd.Map ?? sd.PendingMap) is { } m && world.MapFlags.On(m.Name, MapFlags.NoWarp);

    // ------------------------------------------------------------------ joining

    /// <summary>bg_queue_join_solo. Map queue.</summary>
    public void JoinSolo(string name, Player sd)
    {
        if (world.Data.Battlegrounds.ByName(name) is not { } bg)
        {
            bgs.Warn?.Invoke($"bq_queue_join_solo: Could not find battleground \"{name}\" requested by {sd.Character.Name} (AID: {sd.AccountId} / CID: {sd.CharId})");
            return;
        }
        if (!bg.Solo)
        {
            ApplyResult(BgApplyAck.InvalidApp, name, sd);
            return;
        }
        JoinMulti(name, sd, [sd]); // Join as solo
    }

    /// <summary>bg_queue_join_party: the leader applies for the online members, all on one side. Map queue.</summary>
    public void JoinParty(string name, Player sd)
    {
        if (world.Social.Parties.Of(sd) is not { } p)
        {
            ApplyResult(BgApplyAck.InvalidApp, name, sd);
            return; // Someone has bypassed the client check for being in a party
        }
        foreach (var it in p.Members)
            if (it.Leader && sd.CharId != it.CharId)
            {
                ApplyResult(BgApplyAck.PartyGuildLeader, name, sd);
                return; // Not the party leader
            }
        if (world.Data.Battlegrounds.ByName(name) is not { } bg)
        {
            bgs.Warn?.Invoke($"clif_parse_bg_queue_apply_request: Could not find Battleground: \"{name}\" requested by player: {sd.Character.Name} (AID:{sd.AccountId} CID:{sd.CharId})");
            ApplyResult(BgApplyAck.InvalidName, name, sd);
            return; // Invalid BG name
        }
        if (!bg.Party)
        {
            ApplyResult(BgApplyAck.InvalidApp, name, sd);
            return;
        }
        if (p.Members.Count(m => m.Online) > bg.MaxPlayers)
        {
            ApplyResult(BgApplyAck.PlayerCount, name, sd);
            return; // Too many party members online
        }
        List<Player> list = [];
        foreach (var it in p.Members)
        {
            if (list.Count == bg.MaxPlayers) break;
            if (it.Online && world.OnlineByChar(it.CharId) is { } pl) list.Add(pl);
        }
        JoinMulti(name, sd, list); // Join as party, all on the same side of the BG
    }

    /// <summary>bg_queue_join_guild: the guild master applies for the online members, all on one side. Map queue.</summary>
    public void JoinGuild(string name, Player sd)
    {
        if (sd.Character.GuildId is not > 0 || world.Guilds.Find(sd.Character.GuildId.Value) is not { } g)
        {
            ApplyResult(BgApplyAck.InvalidApp, name, sd);
            return; // Someone has bypassed the client check for being in a guild
        }
        if (sd.Character.Name != g.Master)
        {
            ApplyResult(BgApplyAck.PartyGuildLeader, name, sd);
            return; // Not the guild leader
        }
        if (world.Data.Battlegrounds.ByName(name) is not { } bg)
        {
            bgs.Warn?.Invoke($"clif_parse_bg_queue_apply_request: Could not find Battleground: \"{name}\" requested by player: {sd.Character.Name} (AID:{sd.AccountId} CID:{sd.CharId})");
            ApplyResult(BgApplyAck.InvalidName, name, sd);
            return; // Invalid BG name
        }
        if (!bg.Guild)
        {
            ApplyResult(BgApplyAck.InvalidApp, name, sd);
            return;
        }
        if (g.ConnectMember > bg.MaxPlayers)
        {
            ApplyResult(BgApplyAck.PlayerCount, name, sd);
            return; // Too many guild members online
        }
        List<Player> list = [];
        foreach (var it in g.Members)
        {
            if (list.Count == bg.MaxPlayers) break;
            if (it.Online != 0 && world.OnlineByChar(it.CharId) is { } pl) list.Add(pl);
        }
        JoinMulti(name, sd, list); // Join as guild, all on the same side of the BG
    }

    /// <summary>
    /// bg_queue_join_multi: list (the requester included) joins one side of the first open queue of the battleground.
    /// Map queue (the requester's). Members on another map do their own checks on their map's actor and join after.
    /// </summary>
    public void JoinMulti(string name, Player sd, List<Player> list)
    {
        if (world.Data.Battlegrounds.ByName(name) is not { } bg)
        {
            bgs.Warn?.Invoke($"bq_queue_join_multi: Could not find battleground \"{name}\" requested by {sd.Character.Name} (AID: {sd.AccountId} / CID: {sd.CharId})");
            return;
        }
        if (sd.Map is not { } map || !CheckJoinable(map, bg, sd, name)) return;
        list = [.. list];
        List<Player> later = [];
        BattlegroundQueue? found = null;
        bool teamB = false;
        lock (_lock)
        {
            foreach (var queue in Queues)
            {
                if (queue.Id != bg.Id || queue.State is BgQueueState.SetupDelay or BgQueueState.Ended) continue;
                // Make sure there's enough space on one side to join as a party/guild in this queue
                if (queue.TeamA.Count + list.Count > bg.MaxPlayers && queue.TeamB.Count + list.Count > bg.MaxPlayers) break;
                var r = Random.Shared.Next(100) < 50; // rnd_chance(50, 100)
                teamB = r;
                if (queue.State == BgQueueState.Active)
                {
                    // If one team has lesser members try to balance (on an active BG)
                    if (r && queue.TeamA.Count < queue.TeamB.Count) teamB = false;
                    else if (!r && queue.TeamB.Count < queue.TeamA.Count) teamB = true;
                }
                else if ((teamB ? queue.TeamB : queue.TeamA).Count + list.Count > bg.RequiredPlayers)
                    teamB = !r; // If the designated team is full, put the player into the other team
                var team = teamB ? queue.TeamB : queue.TeamA;
                while (list.Count > 0 && team.Count < bg.MaxPlayers)
                {
                    var sd2 = list[^1];
                    list.RemoveAt(list.Count - 1);
                    if (QueueIdOf(sd2) > 0) continue;
                    if (sd2 != sd && sd2.Map is { } m2 && !m2.Actor.IsCurrent)
                    {
                        later.Add(sd2); // bg_queue_check_joinable on the member's own map
                        continue;
                    }
                    if (sd2 != sd && (sd2.Map is not { } own || !CheckJoinable(own, bg, sd2, name))) continue;
                    Add(queue, team, sd2, name);
                }
                found = queue;
                break;
            }
            if (found is not null) AfterJoin(found, bg, teamB, name);
        }
        if (found is null)
        {
            // Something went wrong, sends reconnect and then reapply message to client.
            ApplyResult(BgApplyAck.Reconnect, name, sd);
            return;
        }
        foreach (var sd2 in later)
            OnActor(sd2, m2 =>
            {
                if (QueueIdOf(sd2) > 0 || !CheckJoinable(m2, bg, sd2, name)) return;
                lock (_lock)
                {
                    if (found.State is BgQueueState.SetupDelay or BgQueueState.Ended) return;
                    var team = teamB ? found.TeamB : found.TeamA;
                    if (team.Count >= bg.MaxPlayers) return;
                    Add(found, team, sd2, name);
                    AfterJoin(found, bg, teamB, name);
                }
            });
    }

    private void Add(BattlegroundQueue queue, List<Player> team, Player sd2, string name)
    {
        SetQueueId(sd2, queue.QueueId);
        team.Add(sd2);
        ApplyResult(BgApplyAck.Accept, name, sd2);
        sd2.Send(new ZcNotifyEntryQueueApply { Name = Name24(name), Rank = queue.TeamA.Count + queue.TeamB.Count }); // clif_bg_queue_apply_notify
    }

    /// <summary>The end of bg_queue_join_multi. Under the lock.</summary>
    private void AfterJoin(BattlegroundQueue queue, BattlegroundType bg, bool teamB, string name)
    {
        if (queue.State == BgQueueState.Active) // Battleground is already active
        {
            foreach (var pl in teamB ? queue.TeamB : queue.TeamA)
            {
                if (queue.Map is { } qm && string.Equals((pl.Map ?? pl.PendingMap)?.Name, qm.Map, StringComparison.OrdinalIgnoreCase)) continue;
                SetActiveTimer(pl);
                LobbyNotify(name, pl);
            }
        }
        else if (queue.State == BgQueueState.Setup && queue.TeamB.Count >= bg.RequiredPlayers && queue.TeamA.Count >= bg.RequiredPlayers) // Enough players have joined
            OnReady(name, queue);
    }

    // ------------------------------------------------------------------ the per-player accept timer (pc.cpp)

    /// <summary>pc_set_bg_queue_timer: 20 s to accept, then pc_on_expire_active takes the player out of the queue.</summary>
    private void SetActiveTimer(Player sd)
    {
        var st = States.GetValue(sd, _ => new State());
        st.Active?.Cancel();
        st.Active = null;
        if (Host(sd) is not { } host) return;
        void Arm(MapInstance h) => st.Active = h.Actor.AddTimer(h.Now + 20000, _ =>
        {
            st.Active = null;
            Leave(sd);
            EntryInit(sd);
        });
        if (host.Actor.IsCurrent) Arm(host);
        else host.Actor.Post(() => Arm(host));
    }

    /// <summary>pc_delete_bg_queue_timer.</summary>
    private static void DeleteActiveTimer(Player sd)
    {
        if (!States.TryGetValue(sd, out var st)) return;
        st.Active?.Cancel();
        st.Active = null;
    }

    private static MapInstance? Host(Player sd) => sd.Map ?? sd.PendingMap;

    /// <summary>Runs job on sd's map actor (now when already there).</summary>
    private static void OnActor(Player sd, Action<MapInstance> job)
    {
        if (Host(sd) is not { } m) return;
        if (m.Actor.IsCurrent) job(m);
        else m.Actor.Post(() => { if (Host(sd) is { } now) job(now); });
    }

    /// <summary>The actor that runs the queue timers: the current one, else sd's.</summary>
    private static MapInstance? TimerHost(Player? sd, BattlegroundQueue queue) =>
        sd is not null && Host(sd) is { } m ? m : queue.TeamA.Concat(queue.TeamB).Select(Host).FirstOrDefault(m => m is not null);

    private static TimerHandle? AddTimer(MapInstance? host, long delay, Action job)
    {
        if (host is null) return null;
        if (host.Actor.IsCurrent) return host.Actor.AddTimer(host.Now + delay, _ => job());
        var handle = new TimerHandle(); // cancelled before it is armed: the posted job sees it
        host.Actor.Post(() =>
        {
            if (handle.IsCancelled) return;
            var real = host.Actor.AddTimer(host.Now + delay, _ => { if (!handle.IsCancelled) job(); });
            handle.Due = real.Due;
        });
        return handle;
    }

    // ------------------------------------------------------------------ leaving and clearing

    /// <summary>bg_queue_clear: the timers stop; when ended the queue is emptied for the next one. Under the lock.</summary>
    private void Clear(BattlegroundQueue? queue, bool ended)
    {
        if (queue is null) return;
        queue.TidRequeue?.Cancel(); queue.TidRequeue = null;
        queue.TidExpire?.Cancel(); queue.TidExpire = null;
        queue.TidStart?.Cancel(); queue.TidStart = null;
        if (!ended) return;
        if (queue.Map is not null)
        {
            queue.Map.IsReserved = false; // Remove reservation to free up for future queue
            queue.Map = null;
        }
        foreach (var sd in queue.TeamA) SetQueueId(sd, 0);
        foreach (var sd in queue.TeamB) SetQueueId(sd, 0);
        queue.TeamA.Clear();
        queue.TeamB.Clear();
        queue.AcceptedPlayers = 0;
        queue.State = BgQueueState.Setup;
    }

    /// <summary>bg_queue_leave_sub. Under the lock.</summary>
    private bool LeaveSub(Player sd, List<Player> members, bool applySc)
    {
        var i = members.IndexOf(sd);
        if (i < 0) return false;
        members.RemoveAt(i);
        if (applySc) // sc_start(nullptr, sd, SC_ENTRY_QUEUE_APPLY_DELAY, 100, 1, 60000)
            OnActor(sd, m => StartSc(m, sd, "ENTRY_QUEUE_APPLY_DELAY", 60000));
        SetQueueId(sd, 0);
        DeleteActiveTimer(sd);
        return true;
    }

    private void StartSc(MapInstance m, Player sd, string name, long duration)
    {
        if (world.Data.StatusChanges.IdOf(name) is >= 0 and var type) StatusChange.Start(m, null, sd, type, 100, 1, duration);
    }

    /// <summary>bg_queue_leave: applySc gives the apply delay (not on logout).</summary>
    public bool Leave(Player sd, bool applySc = true)
    {
        if (QueueIdOf(sd) == 0) return false;
        DeleteActiveTimer(sd);
        lock (_lock)
        {
            foreach (var queue in Queues)
            {
                if (QueueIdOf(sd) != queue.QueueId) continue;
                if (!LeaveSub(sd, queue.TeamA, applySc) && !LeaveSub(sd, queue.TeamB, applySc))
                {
                    bgs.Warn?.Invoke($"bg_queue_leave: Couldn't find player {sd.Character.Name} in battlegrounds queue.");
                    return false;
                }
                // If there are no players left in the queue (that hasn't started), discard it
                if (queue.State is BgQueueState.Setup or BgQueueState.SetupDelay && queue.TeamA.Count == 0 && queue.TeamB.Count == 0)
                    Clear(queue, true);
                return true;
            }
        }
        return false;
    }

    /// <summary>bg_queue_reservation, the queue part: ended marks the queue ended; unbooking clears it.</summary>
    internal void OnReservation(BattlegroundMap map, bool state, bool ended)
    {
        lock (_lock)
            foreach (var queue in Queues)
                if (queue.Map == map)
                {
                    if (ended) queue.State = BgQueueState.Ended; // The ended flag is applied from bg_reserve (bg_unbook clears it for the next queue)
                    if (!state) Clear(queue, true);
                }
    }

    // ------------------------------------------------------------------ ready, accept, start

    /// <summary>bg_queue_on_ready: reserve a map and ask everyone to enter (20 s to accept). Under the lock.</summary>
    private bool OnReady(string name, BattlegroundQueue queue, Player? host = null)
    {
        if (world.Data.Battlegrounds.Get(queue.Id) is not { } bg)
        {
            bgs.Warn?.Invoke($"bg_queue_on_ready: Couldn't find battleground ID {queue.Id} in battlegrounds database.");
            return false;
        }
        if (queue.TeamA.Count < queue.RequiredPlayers || queue.TeamB.Count < queue.RequiredPlayers)
            return false; // Return players to the queue and stop reapplying the timer
        var reserved = false;
        foreach (var map in bg.Maps)
            if (!map.IsReserved)
            {
                map.IsReserved = true;
                reserved = true;
                queue.Map = map;
                break;
            }
        var th = TimerHost(host, queue);
        if (!reserved) // All the battleground maps are reserved. Set a timer to check for an open battleground every 10 seconds.
        {
            queue.TidRequeue = AddTimer(th, 10000, () => OnReadyLoopback(queue.QueueId));
            return false;
        }
        queue.State = BgQueueState.SetupDelay;
        queue.TidExpire = AddTimer(th, 20000, () => OnReadyExpire(queue.QueueId));
        foreach (var sd in queue.TeamA) LobbyNotify(name, sd);
        foreach (var sd in queue.TeamB) LobbyNotify(name, sd);
        return true;
    }

    /// <summary>bg_on_ready_loopback.</summary>
    private void OnReadyLoopback(int queueId)
    {
        lock (_lock)
        {
            if (Queues.FirstOrDefault(q => q.QueueId == queueId) is not { } queue)
            {
                bgs.Warn?.Invoke($"bg_on_ready_loopback: Invalid battleground queue {queueId}.");
                return;
            }
            queue.TidRequeue = null;
            if (world.Data.Battlegrounds.Get(queue.Id) is { } bg) OnReady(bg.Name, queue);
            else bgs.Warn?.Invoke($"bg_on_ready_loopback: Can't find battleground {queue.Id} in the battlegrounds database.");
        }
    }

    /// <summary>bg_on_ready_expire: not everyone accepted in time.</summary>
    private void OnReadyExpire(int queueId)
    {
        lock (_lock)
        {
            if (Queues.FirstOrDefault(q => q.QueueId == queueId) is not { } queue)
            {
                bgs.Warn?.Invoke($"bg_on_ready_expire: Invalid battleground queue {queueId}.");
                return;
            }
            queue.TidExpire = null;
            var bgName = world.Data.Battlegrounds.Get(queue.Id)?.Name ?? "";
            foreach (var sd in queue.TeamA) { ApplyResult(BgApplyAck.QueueFinished, bgName, sd); EntryInit(sd); }
            foreach (var sd in queue.TeamB) { ApplyResult(BgApplyAck.QueueFinished, bgName, sd); EntryInit(sd); }
            Clear(queue, true);
        }
    }

    /// <summary>bg_on_ready_start.</summary>
    private void OnReadyStart(int queueId)
    {
        lock (_lock)
        {
            if (Queues.FirstOrDefault(q => q.QueueId == queueId) is not { } queue)
            {
                bgs.Warn?.Invoke($"bg_on_ready_start: Invalid battleground queue {queueId}.");
                return;
            }
            queue.TidStart = null;
            StartBattleground(queue);
        }
    }

    /// <summary>bg_queue_on_accept_invite. Map queue.</summary>
    public void OnAcceptInvite(Player sd)
    {
        lock (_lock)
        {
            if (Queues.FirstOrDefault(q => q.QueueId == QueueIdOf(sd)) is not { } queue)
            {
                bgs.Warn?.Invoke($"bg_queue_on_accept_invite: Couldn't find player {sd.Character.Name} in battlegrounds queue.");
                return;
            }
            queue.AcceptedPlayers++;
            var mapName = queue.Map?.Map ?? "";
            sd.Send(new ZcReplyAckLobbyAdmission { Result = 1, Name = Name24(mapName), LobbyName = Name24(mapName) }); // clif_bg_queue_ack_lobby
            if (queue.State == BgQueueState.Active) // Battleground is already active
                JoinActive(sd, queue);
            else if (queue.State == BgQueueState.SetupDelay && queue.AcceptedPlayers == queue.RequiredPlayers * 2)
            {
                queue.TidExpire?.Cancel();
                queue.TidExpire = null;
                // Check player's current position for mapflag check
                if (NowarpCheck && MapflagCheck(queue)) return;
                var delay = (world.Data.Battlegrounds.Get(queue.Id)?.StartDelay ?? 0) * 1000L;
                queue.TidStart = AddTimer(TimerHost(sd, queue), delay, () => OnReadyStart(queue.QueueId));
            }
        }
    }

    /// <summary>bg_join_active: sd enters the running battleground of its queue side. Under the lock.</summary>
    private void JoinActive(Player sd, BattlegroundQueue queue)
    {
        // Check player's current position for mapflag check
        if (NowarpCheck && OnNowarpMap(sd))
        {
            MessageColor(sd, Msg(337)); // You can't apply to a battleground queue from this map.
            Leave(sd);
            EntryInit(sd);
            return;
        }
        DeleteActiveTimer(sd); // Cancel timer so player doesn't leave the queue.
        foreach (var (members, teamId) in new[] { (queue.TeamA, queue.Team1Id), (queue.TeamB, queue.Team2Id) })
        {
            if (!members.Contains(sd)) continue;
            if (bgs.Team(teamId) is not { } team)
            {
                Leave(sd);
                ApplyResult(BgApplyAck.Reconnect, world.Data.Battlegrounds.Get(queue.Id)?.Name ?? "", sd);
                EntryInit(sd);
                return;
            }
            EntryInit(sd);
            bgs.Join(teamId, sd, true);
            if (team.ActiveEvent.Length > 0) world.RaiseEvent(new GameApi.PlayerNpcEvent(team.ActiveEvent, sd.CharId));
            return;
        }
    }

    /// <summary>bg_mapflag_check: members standing on a nowarp map leave the queue; the queue waits again. Under the lock.</summary>
    private bool MapflagCheck(BattlegroundQueue queue)
    {
        if (!NowarpCheck) return false;
        var found = false;
        foreach (var sd in queue.TeamA.Concat(queue.TeamB).ToList())
            if (OnNowarpMap(sd))
            {
                MessageColor(sd, Msg(337)); // You can't apply to a battleground queue from this map.
                Leave(sd);
                EntryInit(sd);
                found = true;
            }
        if (found)
        {
            queue.State = BgQueueState.Setup; // Set back to queueing state
            queue.AcceptedPlayers = 0; // Reset acceptance count
            if (queue.Map is not null) // Free map to avoid creating a reservation delay
            {
                queue.Map.IsReserved = false;
                queue.Map = null;
            }
            foreach (var sd in queue.TeamA.Concat(queue.TeamB))
                MessageColor(sd, Msg(340)); // Participants were unable to join. Delaying entry for more participants.
        }
        return found;
    }

    /// <summary>bg_queue_start_battleground: two teams, everyone joins, the map's start event runs. Under the lock.</summary>
    private void StartBattleground(BattlegroundQueue queue)
    {
        if (world.Data.Battlegrounds.Get(queue.Id) is null)
        {
            Clear(queue, true);
            bgs.Warn?.Invoke($"bg_queue_start_battleground: Could not find battleground ID {queue.Id} in battlegrounds database.");
            return;
        }
        // Check player's current position for mapflag check
        if (NowarpCheck && MapflagCheck(queue)) return;
        if (queue.Map is not { } map) return;
        var team1 = bgs.Create(map.Map, map.Team1);
        var team2 = bgs.Create(map.Map, map.Team2);
        foreach (var sd in queue.TeamA) { EntryInit(sd); bgs.Join(team1, sd, true); }
        foreach (var sd in queue.TeamB) { EntryInit(sd); bgs.Join(team2, sd, true); }
        (queue.Team1Id, queue.Team2Id) = (team1, team2);
        // mapreg_setreg(team1.bg_id_var / team2.bg_id_var) and npc_event_do(bgcallscript), on the script runtime
        world.RaiseEvent(new GameApi.BattlegroundQueueStarted(map.Team1.BgIdVar, team1, map.Team2.BgIdVar, team2, map.StartEvent));
        queue.State = BgQueueState.Active;
        Clear(queue, false);
    }

    /// <summary>bg_team_leave with deserter: SC_ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT for the battleground's deserter time.</summary>
    /// <param name="on">The map actor running now, for a player already off every map (logging out): started there at once, so
    /// the logout save has it.</param>
    internal void Deserter(Player sd, int seconds, MapInstance? on = null)
    {
        if (on is not null && on.Actor.IsCurrent) StartSc(on, sd, "ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT", seconds * 1000L);
        else OnActor(sd, m => StartSc(m, sd, "ENTRY_QUEUE_NOTIFY_ADMISSION_TIME_OUT", seconds * 1000L));
    }
}
