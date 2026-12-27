// NPC scripts at run time: a click or an OnTouch area starts the NPC's script with the
// player attached, dialog commands stop it, and the player's answer runs it again; NPC events
// (OnInit, OnTimer, clock events, player events, monster event labels) run the NPC's labels.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:2211-2297 npc_click (NPCTYPE_SCRIPT: run_script(script, 0, sd->id, nd->id))
//  - src/map/npc.cpp:2304-2380 npc_scriptcont (STOP -> RUN, RERUNLINE kept, CLOSE -> END)
//  - src/map/npc.cpp:1175-1203 npc_event_dequeue, 1210-1243 npc_event_export, 1251-1340 npc_event_doall_sub,
//    npc_event_do_sub, npc_event_do_id, npc_event_do, npc_event_doall(_id), 1367-1425 npc_event_do_clock,
//    npc_event_do_oninit, 1430-1460 npc_timerevent_export, 1469-1530 npc_timerevent, 1534-1586
//    npc_timerevent_start, 1590-1630 npc_timerevent_stop, 1638-1696 npc_timerevent_quit, 1703-1716
//    npc_gettimerevent_tick, 1721-1743 npc_settimerevent_tick, 1745-1789 npc_event_sub, 1794-1825 npc_event
//  - src/map/npc.cpp:4266-4307 npc_convertlabel_db (the label list order), 5823-5834 npc_script_event,
//    5970-6036 npc_get_script_event_name / npc_read_event_script
//  - src/map/pc.cpp:11687-11722 pc_eventtimer / pc_addeventtimer (the 100 ms dequeue timer)
//  - src/map/mob.cpp:3592-3609 (mob_dead: the monster's event label, NPCE_KILLNPC and the KILLED* params)
//  - src/map/pc.cpp:9883 and 9946-9949 (pc_dead: SP_KILLERRID, NPCE_DIE, SP_KILLEDRID, NPCE_KILLPC)
//  - src/map/script.cpp:4186-4198 run_script, 4224-4250 run_script_timer, 4482-4520 the end of
//    run_script_main, 4300-4345 script_attach_state / script_detach_state, 13343-13350 script_detach_rid
//
// Threads (PRD §6.2, P3). A script with a player attached runs on that player's map actor. A script
// without a player (OnInit, OnTimer, clock events, donpcevent, a monster label nobody killed) runs on
// the NPC event actor (IScriptScheduler.PostNpc). Map actors only post to the NPC actor, never wait
// for it, so the NPC actor may wait for maps (sync Game API calls) without a deadlock. NPC variables
// (.var, ScriptCode.Local) and the variable stores lock themselves (RegDb); the runtime's own tables
// (scripts per player, event queues, NPC timers) are kept under one lock that is never held while a
// script or the Game API runs.
//
// Differences on purpose:
// - The script never blocks a thread: a waiting command hands the Game API's ValueTask to
//   Await, and the answer is posted back to the player's map queue (IScriptScheduler).
// - sd->npc_id is the Game API dialog session: opened when the script starts, released when
//   it ends (Dialog.Release sends nothing, like script_detach_state).
// - donpcevent of a script with a player runs the label on the NPC event actor after the script's current run, not
//   inside it. Between scripts without a player it runs inside the command, like rathena.
// - A player can run one script: a timer event attached to a player who already runs one, or attachrid
//   onto a busy player, does not back up and replace the running script (st->bk_st); the timer
//   event is skipped and attachrid attaches without a dialog.
// - st->rid is a character id here (the runtime's convention); playerattached and the KILLER/KILLED
//   params give account ids like rathena.
//
// Left out: instance event blocking (npc_event_export for instance maps), OnWhisperGlobal,
// OnTouchNPC, NPCE_BASELVUP/JOBLVUP/IDENTIFY player events, path events (npc_event_doall_path),
// npc_event_runall's console count line. The secure NPC idle timeout belongs to the Game API dialog session
// (Core/Api/DialogSessions.cs) and ends the script through the step it waits at.
using System.Runtime.CompilerServices;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

/// <summary>Where the runtime runs work: on the map queue of a player, or on the NPC event actor (P3).</summary>
public interface IScriptScheduler
{
    /// <summary>Runs job on the player's map queue, after the current job.</summary>
    void Post(int charId, Action job);

    /// <summary>Runs job on the player's map queue after ms milliseconds (sleep2, attached timers, event dequeue).</summary>
    void After(int charId, int ms, Action job);

    /// <summary>gettick(): the game clock in milliseconds.</summary>
    long NowMs { get; }

    /// <summary>Runs job on the NPC event actor (scripts without a player).</summary>
    void PostNpc(Action job) => Post(0, job);

    /// <summary>Is the caller a job of the NPC event actor?</summary>
    bool OnNpcActor => false;

    /// <summary>Runs job on the NPC event actor after ms milliseconds (OnTimer, sleep without a player, the clock).</summary>
    void AfterNpc(int ms, Action job) => After(0, ms, job);
}

/// <summary>An NPC the runtime can run: unit id, unique name and code (duplicates share their source's code).</summary>
public sealed record NpcScriptEntry(int NpcId, string ExName, string Name, ScriptCode Code);

/// <summary>The NPCE_* player events of npc_read_event_script.</summary>
public enum NpcScriptEvent { Login, Logout, LoadMap, BaseLvUp, JobLvUp, Die, KillPc, KillNpc, Identify }

public sealed partial class NpcRuntime : INpcScriptHost, IScriptClock
{
    /// <summary>MAX_EVENTQUEUE (src/map/pc.hpp).</summary>
    public const int MaxEventQueue = 2;
    /// <summary>EVENT_NAME_LENGTH = NAME_LENGTH * 2 + 3 (src/map/npc.hpp): the buffer, with its zero.</summary>
    public const int EventNameLength = 24 * 2 + 3 + 26;
    /// <summary>NAME_LENGTH: a label longer than this is not put on the label list.</summary>
    public const int NameLength = 24;
    /// <summary>SP_KILLEDGID, SP_KILLERRID, SP_KILLEDRID (src/map/map.hpp:509-513).</summary>
    public const int SpKilledGid = 118, SpKillerRid = 121, SpKilledRid = 122;

    private readonly IGameApi _api;
    private readonly IScriptScheduler _scheduler;
    private readonly Action<string> _log;
    private readonly Random _random;
    private readonly object _gate = new();
    private readonly Dictionary<int, NpcState> _npcs = [];
    private readonly Dictionary<string, int> _byExName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Running> _byChar = [];
    private readonly ConditionalWeakTable<ScriptState, Running> _byState = [];
    private readonly StrDb<EventData> _events = new(EventNameLength);
    private readonly Dictionary<string, List<EventData>> _eventsNoCase = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<NpcScriptEvent, List<EventData>> _scriptEvents = [];
    private readonly Dictionary<int, List<string>> _eventQueue = [];
    private readonly Dictionary<int, TimerEventData> _charTimer = [];
    private readonly Dictionary<(int CharId, int Type), long> _params = [];
    private readonly List<IDisposable> _subscriptions = [];
    private bool _eventsRead;
    private (int Min, int Hour, int MDay) _clockPrev; // static struct tm ev_tm_b (zeroed)

    public NpcRuntime(ScriptEnvironment env, CommandRegistry commands, IGameApi api, IScriptScheduler scheduler, Action<string>? log = null, int seed = 0,
        ScriptVariables? variables = null)
    {
        _api = api;
        _scheduler = scheduler;
        _log = log ?? (_ => { });
        _random = seed == 0 ? new Random() : new Random(seed);
        // add_str("@menu") happens at run time in rathena; done once here (the string table locks, StringTable.cs)
        env.Str.Add("@menu");
        Vars = variables ?? new ScriptVariables(env.Str, IsAttached, AccountOfChar);
        Vm = new ScriptVm(env, this, commands);
        LocalNow = () => WallClock.GetLocalNow().DateTime;
    }

    public ScriptVm Vm { get; }
    public IGameApi Api => _api;
    public IScriptScheduler Scheduler => _scheduler;
    public IScriptVariableStore Variables => Vars;
    /// <summary>The variable stores, with accessors for other systems (ScriptVariables.GetNum, SetNum ...).</summary>
    public ScriptVariables Vars { get; }
    /// <summary>time(nullptr) of the scripts: the world's wall clock (NpcSetup sets it; tests may set a fake one).</summary>
    public TimeProvider WallClock { get; set; } = TimeProvider.System;
    /// <summary>The local time for clock events and gettime: WallClock's local time unless a test or the MCP clock tool sets it.</summary>
    public Func<DateTime> LocalNow { get; set; }
    DateTime IScriptClock.LocalNow() => LocalNow();
    long IScriptClock.TickMs => _scheduler.NowMs;
    IScriptClock IScriptHost.Clock => this;

    private int AccountOfChar(int charId) =>
        charId != 0 && _api.Player.Get(new CallContext(Caller.System), charId) is { Ok: true, Value: { } p } ? p.AccountId : 0;

    // ------------------------------------------------------------------ NPCs and their events

    private sealed class NpcState(NpcScriptEntry entry)
    {
        public NpcScriptEntry Entry { get; } = entry;
        public int Id => Entry.NpcId;
        /// <summary>u.scr.timer_event: OnTimer labels sorted by time.</summary>
        public readonly List<(int Timer, int Pos)> TimerEvents = [];
        /// <summary>u.scr.timer: the timer's value when it last started, stopped or ran an event.</summary>
        public long Timer;
        /// <summary>u.scr.timertick: when the timer started (0 = stopped).</summary>
        public long TimerTick;
        /// <summary>u.scr.timerid: the pending NPC timer, null for INVALID_TIMER.</summary>
        public TimerEventData? Pending;
        /// <summary>u.scr.rid: the player the timer is attached to (character id).</summary>
        public int Rid;
    }

    /// <summary>struct event_data: the NPC and the label position.</summary>
    private sealed record EventData(NpcState Npc, int Pos, string Name);

    /// <summary>struct timer_event_data.</summary>
    private sealed class TimerEventData(NpcState nd)
    {
        public NpcState Npc { get; } = nd;
        public int Rid;
        public int Next;
        public long Time;
        public bool Cancelled;
    }

    /// <summary>
    /// npc_parse_script / npc_parse_duplicate after the NPC exists: its label list (npc_convertlabel_db over
    /// the parser's label db), the exported "On" events and the OnTimer list.
    /// </summary>
    public void Register(NpcScriptEntry npc)
    {
        lock (_gate)
        {
            var nd = new NpcState(npc);
            _npcs[npc.NpcId] = nd;
            _byExName[npc.ExName] = npc.NpcId;
            foreach (var (name, pos) in LabelList(npc.Code))
            {
                if (EventExport(nd, name, pos))
                    _log($"npc_parse_script : duplicate event {npc.ExName}::{name} ({npc.Code.File})");
                TimerEventExport(nd, name, pos);
            }
            _eventsRead = false;
        }
    }

    /// <summary>label_db->foreach(npc_convertlabel_db): the parser's labels in strdb foreach order.</summary>
    private static IEnumerable<(string Name, int Pos)> LabelList(ScriptCode code)
    {
        var db = new StrDb<int>(50); // strdb_alloc(DB_OPT_DUP_KEY, 50) (script.cpp:4851)
        foreach (var l in code.Labels) db.Put(l.Name, l.Pos);
        foreach (var (key, pos) in db.ForEach())
        {
            var len = 0;
            while (len < key.Length && (CType.IsAlnum(key[len]) || key[len] == '_')) len++;
            if (len > NameLength) continue; // label name longer than NAME_LENGTH
            yield return (CType.Latin1(key.AsSpan(0, Math.Min(key.Length, NameLength - 1))), pos);
        }
    }

    /// <summary>npc_event_export: true when an event of the same name existed (it is replaced).</summary>
    private bool EventExport(NpcState nd, string lname, int pos)
    {
        if (lname.Length < 2 || char.ToUpperInvariant(lname[0]) != 'O' || char.ToUpperInvariant(lname[1]) != 'N') return false;
        var key = Truncate($"{nd.Entry.ExName}::{lname}");
        var ev = new EventData(nd, pos, key);
        var existed = _events.Put(CType.Bytes(key), ev);
        if (!_eventsNoCase.TryGetValue(key, out var list)) _eventsNoCase[key] = list = [];
        list.RemoveAll(e => e.Name == key);
        list.Add(ev);
        return existed;
    }

    /// <summary>The event's NPC still runs (npc_unload_ev drops the events of an unloaded NPC). Under _gate.</summary>
    private bool Live(EventData ev) => _npcs.GetValueOrDefault(ev.Npc.Id) == ev.Npc;

    /// <summary>snprintf into a char[EVENT_NAME_LENGTH].</summary>
    private static string Truncate(string s) => s.Length < EventNameLength ? s : s[..(EventNameLength - 1)];

    /// <summary>npc_timerevent_export: OnTimer&lt;n&gt; labels, sorted by time (stable).</summary>
    private static void TimerEventExport(NpcState nd, string lname, int pos)
    {
        const string prefix = "OnTimer";
        if (!lname.StartsWith(prefix, StringComparison.Ordinal)) return;
        var rest = lname[prefix.Length..];
        // sscanf("%11d%n") then lname[k] == '\0'
        var k = 0;
        if (k < rest.Length && rest[k] is '+' or '-') k++;
        var digits = k;
        while (k < rest.Length && k < 11 && char.IsAsciiDigit(rest[k])) k++;
        if (k == digits || k != rest.Length || !int.TryParse(rest, out var t)) return;
        var j = 0;
        while (j < nd.TimerEvents.Count && nd.TimerEvents[j].Timer <= t) j++;
        nd.TimerEvents.Insert(j, (t, pos));
    }

    public int FindNpc(string exName) { lock (_gate) return _byExName.GetValueOrDefault(exName); }

    public NpcScriptEntry? Npc(int npcId) { lock (_gate) return _npcs.GetValueOrDefault(npcId)?.Entry; }

    /// <summary>The events ev_db holds, in db_foreach order (what OnInit and npc_event_doall walk).</summary>
    public IReadOnlyList<string> EventNames() { lock (_gate) return [.. _events.ForEach().Select(e => e.Data.Name)]; }

    /// <summary>npc_read_event_script: the NPCE_* lists in ev_db iterator order. Called again after registrations.</summary>
    private void ReadEventScript()
    {
        if (_eventsRead) return;
        _scriptEvents.Clear();
        foreach (var type in Enum.GetValues<NpcScriptEvent>())
        {
            var name = "::" + ScriptEventName(type);
            var list = new List<EventData>();
            foreach (var (key, ev) in _events.InOrder())
            {
                var p = Array.IndexOf(key, (byte)':');
                if (p >= 0 && string.Equals(CType.Latin1(key.AsSpan(p)), name, StringComparison.OrdinalIgnoreCase)) list.Add(ev);
            }
            _scriptEvents[type] = list;
        }
        _eventsRead = true;
    }

    /// <summary>npc_get_script_event_name (script_config defaults, script.cpp:263-306).</summary>
    public static string ScriptEventName(NpcScriptEvent type) => type switch
    {
        NpcScriptEvent.Login => "OnPCLoginEvent",
        NpcScriptEvent.Logout => "OnPCLogoutEvent",
        NpcScriptEvent.LoadMap => "OnPCLoadMapEvent",
        NpcScriptEvent.BaseLvUp => "OnPCBaseLvUpEvent",
        NpcScriptEvent.JobLvUp => "OnPCJobLvUpEvent",
        NpcScriptEvent.Die => "OnPCDieEvent",
        NpcScriptEvent.KillPc => "OnPCKillEvent",
        NpcScriptEvent.Identify => "OnPCIdentifyEvent", // script.cpp:271
        _ => "OnNPCKillEvent",
    };

    // ------------------------------------------------------------------ starting the NPCs

    /// <summary>
    /// npc_event_do_oninit on the NPC event actor: OnInit of every NPC in ev_db foreach order, then the clock
    /// timer every second from 100 ms later. Also subscribes to the player events. Returns at once.
    /// </summary>
    /// <summary>OnInit has run (Start); InitCount NPCs had one.</summary>
    public bool InitDone { get; private set; }
    public int InitCount { get; private set; }

    /// <summary>
    /// Done when OnInit has run (or failed). rathena runs npc_event_do_oninit in do_init (map.cpp:5452), before the main
    /// loop reads any socket, so the map server waits for this before it listens (GameServer.RunAsync).
    /// </summary>
    public Task Initialized => _initialized.Task;
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Start()
    {
        SubscribePlayerEvents();
        _scheduler.PostNpc(() =>
        {
            try
            {
                var n = DoAll("OnInit", 0);
                _log($"Event 'OnInit' executed with '{n}' NPCs.");
                InitCount = n;
                InitDone = true;
                _scheduler.AfterNpc(100, ClockTick);
            }
            finally { _initialized.TrySetResult(); }
        });
    }

    private void ClockTick()
    {
        try { DoClock(); }
        catch (Exception ex) { _log($"npc_event_do_clock: {ex}"); }
        _scheduler.AfterNpc(1000, ClockTick);
    }

    /// <summary>npc_event_do_clock: OnMinuteMM, OnClockHHMM, On&lt;Day&gt;HHMM, OnHourHH, OnDayMMDD. Returns the count.</summary>
    public int DoClock()
    {
        var t = LocalNow();
        var c = 0;
        if (t.Minute != _clockPrev.Min)
        {
            c += DoAll($"OnMinute{t.Minute:00}", 0);
            c += DoAll($"OnClock{t.Hour:00}{t.Minute:00}", 0);
            var day = t.DayOfWeek switch
            {
                DayOfWeek.Sunday => "OnSun",
                DayOfWeek.Monday => "OnMon",
                DayOfWeek.Tuesday => "OnTue",
                DayOfWeek.Wednesday => "OnWed",
                DayOfWeek.Thursday => "OnThu",
                DayOfWeek.Friday => "OnFri",
                _ => "OnSat",
            };
            c += DoAll($"{day}{t.Hour:00}{t.Minute:00}", 0);
        }
        if (t.Hour != _clockPrev.Hour) c += DoAll($"OnHour{t.Hour:00}", 0);
        if (t.Day != _clockPrev.MDay) c += DoAll($"OnDay{t.Month:00}{t.Day:00}", 0);
        _clockPrev = (t.Minute, t.Hour, t.Day);
        return c;
    }

    /// <summary>
    /// npc_event_doall_id: runs "::name" of every NPC (ev_db foreach order); with a player attached when charId is
    /// set (through npc_event_sub). Without a player this must run on the NPC event actor. Returns the count.
    /// </summary>
    public int DoAll(string name, int charId)
    {
        var buf = Truncate("::" + name);
        List<(string Key, EventData Ev)> hits;
        lock (_gate)
        {
            hits = [];
            foreach (var (key, ev) in _events.ForEach())
            {
                var p = Array.IndexOf(key, (byte)':'); // match only the event name
                if (p >= 0 && string.Equals(buf, CType.Latin1(key.AsSpan(p)), StringComparison.OrdinalIgnoreCase) && Live(ev))
                    hits.Add((ev.Name, ev));
            }
        }
        foreach (var (key, ev) in hits)
        {
            if (charId != 0) EventSub(charId, ev, key);
            else RunNpc(ev.Npc, ev.Pos);
        }
        return hits.Count;
    }

    /// <summary>
    /// npc_event_do (donpcevent): "NPC::label" without a player, "::label" for every NPC. Runs on the NPC event
    /// actor: at once for a script that is there itself (run_script inside the command: the wizard test's door clears
    /// the room by the room's OnDisable and then sets its own monsters), else after the current job. Returns how many
    /// events it found.
    /// </summary>
    public int DoEvent(string name)
    {
        if (name.Length >= 2 && name[0] == ':' && name[1] == ':')
        {
            int count;
            lock (_gate)
            {
                var buf = Truncate(name);
                count = _events.ForEach().Count(e =>
                {
                    var p = Array.IndexOf(e.Key, (byte)':');
                    return p >= 0 && string.Equals(buf, CType.Latin1(e.Key.AsSpan(p)), StringComparison.OrdinalIgnoreCase) && Live(e.Data);
                });
            }
            if (count > 0) NowOrPosted(() => DoAll(name[2..], 0));
            return count;
        }
        List<EventData> found;
        lock (_gate) found = _eventsNoCase.TryGetValue(name, out var l) ? [.. l.Where(Live)] : [];
        if (found.Count > 0)
            NowOrPosted(() =>
            {
                foreach (var ev in found) RunNpc(ev.Npc, ev.Pos);
            });
        return found.Count;
    }

    /// <summary>Labels that call each other without end would overflow the stack: from this depth on they are posted.</summary>
    private const int MaxEventDepth = 32;
    private int _eventDepth; // only touched on the NPC event actor

    private void NowOrPosted(Action job)
    {
        if (!_scheduler.OnNpcActor || _eventDepth >= MaxEventDepth) { _scheduler.PostNpc(job); return; }
        _eventDepth++;
        try { job(); }
        finally { _eventDepth--; }
    }

    // ------------------------------------------------------------------ events with a player

    /// <summary>npc_click for a script NPC.</summary>
    public bool Click(int npcId, int charId) => Start(npcId, charId, 0);

    /// <summary>
    /// What a map calls for OnTouch_ / OnTouch (npc_event(sd, "exname::label", ontouch)): the event runs, or is queued
    /// while the player runs another script. False when the NPC has no such label.
    /// </summary>
    public bool Event(int npcId, int charId, string label)
    {
        string? name;
        lock (_gate) name = _npcs.TryGetValue(npcId, out var nd) ? Truncate($"{nd.Entry.ExName}::{label}") : null;
        if (name is null) return false;
        var ontouch = label == "OnTouch_" ? 1 : label == "OnTouch" ? 2 : 0;
        bool exists;
        lock (_gate) exists = _events.TryGet(CType.Bytes(name), out var ev) && Live(ev);
        if (!exists)
        {
            if (ontouch == 0) _log($"npc_event: event not found [{name}]");
            return false;
        }
        RunEvent(charId, name, ontouch);
        return true;
    }

    /// <summary>
    /// npc_touch_areanpc2's OnTouchNPC (npc.cpp:2047-2052): run_script(ev->nd->u.scr.script, ev->pos, md->id, ev->nd->id)
    /// with the monster's game id as st->rid, at once on the caller's map actor. No dialog and no event queue: the rid
    /// is not a player. False when the NPC has no such event ("No OnTouchNPC Event").
    /// </summary>
    public bool UnitEvent(int npcId, int unitId, string label)
    {
        EventData? ev;
        lock (_gate)
        {
            var name = _npcs.TryGetValue(npcId, out var nd) ? Truncate($"{nd.Entry.ExName}::{label}") : null;
            ev = name is not null && _events.TryGet(CType.Bytes(name), out var e) && Live(e) ? e : null;
        }
        if (ev is null) return false;
        var r = new Running(ev.Npc.Id);
        Drive(r, () =>
        {
            var st = Vm.Alloc(ev.Npc.Entry.Code, ev.Pos, unitId, ev.Npc.Id);
            st.RidIsUnit = true;
            r.State = st;
            _byState.AddOrUpdate(st, r);
            return Vm.Run(st);
        });
        return true;
    }

    /// <summary>npc_event: the event (exact name) for the player; returns ontouch when it does not exist.</summary>
    public int RunEvent(int charId, string eventName, int ontouch)
    {
        EventData? ev;
        lock (_gate) ev = _events.TryGet(CType.Bytes(eventName), out var e) && Live(e) ? e : null;
        if (ev is null)
        {
            if (ontouch == 0) _log($"npc_event: event not found [{eventName}]");
            return ontouch;
        }
        EventSub(charId, ev, eventName);
        return 0;
    }

    /// <summary>npc_event_sub: queue while the player is busy, skip disabled NPCs, re-check OnTouch areas, run.</summary>
    private int EventSub(int charId, EventData ev, string eventName)
    {
        if (IsBusy(charId))
        {
            lock (_gate)
            {
                if (!_eventQueue.TryGetValue(charId, out var q)) _eventQueue[charId] = q = [];
                if (q.Count < MaxEventQueue)
                {
                    q.Add(eventName); // Event enqueued.
                    return 0;
                }
            }
            _log($"npc_event: player's event queue is full, can't add event '{eventName}' !");
            return 1;
        }
        var ctx = new CallContext(Caller.Npc(ev.Npc.Id), charId);
        var info = _api.Npc.Get(ctx, ev.Npc.Id);
        if (info is { Ok: true, Value: { Enabled: false } })
        {
            // Disabled npc, shouldn't trigger event.
            Dequeue(charId);
            return 2;
        }
        var exname = ev.Npc.Entry.ExName;
        if (eventName == Truncate($"{exname}::OnTouch") || eventName == Truncate($"{exname}::OnTouch_"))
        {
            // recheck some conditions for OnTouch/OnTouch_
            if (info is { Ok: true, Value: { } nd } && _api.Player.Get(ctx, charId) is { Ok: true, Value: { } p })
            {
                int x = nd.X, y = nd.Y, xs = nd.SpanX, ys = nd.SpanY;
                // npc_is_cloaked(ev->nd, sd) (npc.cpp:1780-1781): the cloak as this player sees it, cloakoffnpcself
                // included (local batch 33: Black Shadow#fgtg01's OnTouch never ran after #fgtg01 uncloaked it)
                if (x > 0 && y > 0 && xs > -1 && ys > -1
                        && (p.Position.X < x - xs || p.Position.X > x + xs || p.Position.Y < y - ys || p.Position.Y > y + ys)
                    || (_api.Unit.IsNpcCloaked(ctx, ev.Npc.Id) is { Ok: true } cloak ? cloak.Value : nd.Cloaked))
                {
                    Dequeue(charId);
                    return 2;
                }
            }
        }
        Start(ev.Npc.Id, charId, ev.Pos);
        return 0;
    }

    /// <summary>npc_script_event: every NPC's handler of a player event, with the player attached. Returns the count.</summary>
    public int ScriptEvent(int charId, NpcScriptEvent type)
    {
        List<EventData> list;
        lock (_gate)
        {
            ReadEventScript();
            list = [.. _scriptEvents[type].Where(Live)];
        }
        foreach (var ev in list) EventSub(charId, ev, ev.Name);
        return list.Count;
    }

    /// <summary>npc_event_dequeue: the first queued event runs 100 ms later (pc_addeventtimer).</summary>
    private void Dequeue(int charId)
    {
        string? next = null;
        lock (_gate)
        {
            if (_eventQueue.TryGetValue(charId, out var q) && q.Count > 0)
            {
                next = q[0];
                q.RemoveAt(0);
            }
        }
        if (next is null) return;
        _scheduler.After(charId, 100, () =>
        {
            if (IsAttached(charId)) RunEvent(charId, next, 0); // pc_eventtimer -> npc_event(sd, p, 0)
        });
    }

    /// <summary>The queued events of a player (sd->eventqueue), for tests and tools.</summary>
    public IReadOnlyList<string> QueuedEvents(int charId)
    {
        lock (_gate) return _eventQueue.TryGetValue(charId, out var q) ? [.. q] : [];
    }

    /// <summary>pc_setparam for SP_KILLEDGID / SP_KILLERRID / SP_KILLEDRID (kept by the runtime).</summary>
    public void SetKillParam(int charId, int type, long value)
    {
        lock (_gate) _params[(charId, type)] = value;
    }

    // ------------------------------------------------------------------ the Game API events

    private void SubscribePlayerEvents()
    {
        if (_subscriptions.Count > 0) return;
        var ev = _api.Events;
        _subscriptions.Add(ev.Subscribe<PlayerLogin>(e => Guard(() => ScriptEvent(e.CharId, NpcScriptEvent.Login))));
        _subscriptions.Add(ev.Subscribe<PlayerLogout>(e => Guard(() => Logout(e.CharId))));
        _subscriptions.Add(ev.Subscribe<PlayerMapLoaded>(e => Guard(() =>
        {
            // clif_parse_LoadEndAck: if (mapdata->getMapFlag(MF_LOADEVENT)) npc_script_event(NPCE_LOADMAP)
            if (_api.World.GetMapFlag(new CallContext(Caller.System), e.Map, MapFlagLoadEvent) is { Ok: true, Value: not 0 })
                ScriptEvent(e.CharId, NpcScriptEvent.LoadMap);
        })));
        _subscriptions.Add(ev.Subscribe<PlayerDied>(e => Guard(() =>
        {
            SetKillParam(e.CharId, SpKillerRid, e.KillerId);
            ScriptEvent(e.CharId, NpcScriptEvent.Die);
        })));
        _subscriptions.Add(ev.Subscribe<PlayerKilledPlayer>(e => Guard(() =>
        {
            var victim = _api.Player.Get(new CallContext(Caller.System), e.VictimCharId);
            SetKillParam(e.CharId, SpKilledRid, victim is { Ok: true, Value: { } v } ? v.AccountId : 0);
            ScriptEvent(e.CharId, NpcScriptEvent.KillPc);
        })));
        _subscriptions.Add(ev.Subscribe<PlayerKilledMonster>(e => Guard(() =>
        {
            SetKillParam(e.CharId, SpKilledGid, e.MonsterUnitId);
            SetKillParam(e.CharId, SpKilledRid, e.MobId);
            ScriptEvent(e.CharId, NpcScriptEvent.KillNpc);
        })));
        _subscriptions.Add(ev.Subscribe<MonsterEventDied>(e => Guard(() => MonsterDied(e))));
        _subscriptions.Add(ev.Subscribe<UnitWalkDone>(e => Guard(() =>
        {
            // npc_event_do_id(walk_done_event, bl->id): for the player that walked, else without a player
            if (e.CharId != 0) RunEvent(e.CharId, e.Event, 0);
            else if (DoEvent(e.Event) == 0) _log($"npc_event_do_id: event not found [{e.Event}]");
        })));
        _subscriptions.Add(ev.Subscribe<BattlegroundQueueStarted>(e => Guard(() =>
        {
            // bg_queue_start_battleground: mapreg_setreg(bg_id_var, team id) for both teams, then npc_event_do(bgcallscript)
            if (e.Team1Var.Length > 0) Vars.Server.SetNum(Vars.Uid(e.Team1Var), e.Team1Id);
            if (e.Team2Var.Length > 0) Vars.Server.SetNum(Vars.Uid(e.Team2Var), e.Team2Id);
            if (e.StartEvent.Length > 0) DoEvent(e.StartEvent);
        })));
        _subscriptions.Add(ev.Subscribe<PlayerNpcEvent>(e => Guard(() => { if (e.CharId != 0) RunEvent(e.CharId, e.Event, 0); else DoEvent(e.Event); }))); // npc_event(sd, ev, 0) / npc_event_do(ev): battleground and waiting room events
        _subscriptions.Add(ev.Subscribe<PlayerBaseLevelUp>(e => Guard(() => ScriptEvent(e.CharId, NpcScriptEvent.BaseLvUp))));
        _subscriptions.Add(ev.Subscribe<PlayerJobLevelUp>(e => Guard(() => ScriptEvent(e.CharId, NpcScriptEvent.JobLvUp))));
        _subscriptions.Add(ev.Subscribe<PlayerIdentifiedItem>(e => Guard(() =>
        {
            // skill_identify (skill.cpp:10582-10585): pc_setreg(sd, "@identify_idx", idx), then npc_script_event(NPCE_IDENTIFY)
            Vars.Get(VarScope.CharacterTemp, e.CharId, 0)?.SetNum(Vars.Uid("@identify_idx"), e.InventoryIndex);
            ScriptEvent(e.CharId, NpcScriptEvent.Identify);
        })));
    }

    /// <summary>MF_LOADEVENT of enum e_mapflag (src/map/map.hpp:659).</summary>
    public const int MapFlagLoadEvent = 42;

    private void Guard(Action a)
    {
        try { a(); }
        catch (Exception ex) { _log($"npc event: {ex}"); }
    }

    /// <summary>mob_dead: the monster's event label for the player, or npc_event_do without one.</summary>
    private void MonsterDied(MonsterEventDied e)
    {
        if (e.CharId != 0)
        {
            SetKillParam(e.CharId, SpKilledGid, e.MonsterUnitId);
            SetKillParam(e.CharId, SpKilledRid, e.MobId);
            SetKillParam(e.CharId, SpKillerRid, e.KillerId);
            RunEvent(e.CharId, e.Event, 0);
        }
        else if (DoEvent(e.Event) == 0) _log($"npc_event_do: event not found [{e.Event}]");
    }

    /// <summary>map_quit: NPCE_LOGOUT, then the player's script, queue and attached timer go.</summary>
    private void Logout(int charId)
    {
        ScriptEvent(charId, NpcScriptEvent.Logout);
        Running? r;
        lock (_gate)
        {
            r = _byChar.GetValueOrDefault(charId);
            _eventQueue.Remove(charId);
            foreach (var k in _params.Keys.Where(k => k.CharId == charId).ToList()) _params.Remove(k);
        }
        if (r is not null)
        {
            r.Ended = true;
            DetachRid(r, dequeue: false);
        }
        TimerEventQuit(charId);
        ClearEventTimers(charId); // map_quit: pc_cleareventtimer
    }

    // ------------------------------------------------------------------ running scripts

    private sealed class Running(int npcId)
    {
        public int NpcId { get; } = npcId;
        /// <summary>The attached player with a dialog (sd->npc_id == oid), 0 for none.</summary>
        public int CharId;
        public NpcDialog? Dialog;
        public ScriptState? State;
        public bool Ended;
        public bool InRun;
        public readonly Queue<Func<RunResult>> Deferred = new();
        /// <summary>The pending sleep timer (st->sleep.timer): its wake-up, null when the script is not sleeping.</summary>
        public Action? SleepWake;
    }

    /// <summary>Scripts that sleep (sleep / sleep2 / progressbar), for awake. Under _gate.</summary>
    private readonly HashSet<Running> _sleeping = [];

    /// <summary>
    /// buildin_awake (script.cpp:20436-20477): every sleeping script of the NPC runs its timer now. The wake-up runs
    /// on the queue the timer would have used, right after the current job (rathena calls run_script_timer inline).
    /// </summary>
    public void Awake(int npcId)
    {
        List<Running> list;
        lock (_gate) list = _sleeping.Where(r => r.NpcId == npcId).ToList();
        foreach (var r in list)
        {
            Action? wake;
            lock (_gate)
            {
                wake = r.SleepWake; // tst->sleep.timer == INVALID_TIMER: already awake
                r.SleepWake = null;
                _sleeping.Remove(r);
            }
            if (wake is null || r.State is not { } st) continue; // the old timer now finds SleepWake changed (delete_timer)
            void Run()
            {
                if (!r.Ended) Drive(r, () => Vm.Resume(st)); // run_script_timer
            }
            if (st.Rid != 0) _scheduler.After(st.Rid, 0, Run);
            else _scheduler.AfterNpc(0, Run);
        }
    }

    /// <summary>run_script with a player: opens the dialog session (sd->npc_id) and runs. False when the player is busy.</summary>
    /// <param name="code">The code to run (addrid: the running script's, which may be a function's); null: the NPC's.</param>
    /// <param name="init">Sets variables of the new state before it runs (npc_do_atcmd_event: the .@atcmd_* variables).</param>
    private bool Start(int npcId, int charId, int pos, ScriptCode? code = null, Action<ScriptState>? init = null)
    {
        var e = Npc(npcId);
        if (e is null || IsBusy(charId)) return false;
        var open = _api.Dialog.Open(new CallContext(Caller.Npc(npcId), charId), npcId);
        if (!open.Ok) return false; // the player talks to someone else already
        var r = new Running(npcId) { CharId = charId, Dialog = new NpcDialog(npcId, charId, open.Value) };
        lock (_gate) _byChar[charId] = r;
        Drive(r, () =>
        {
            var st = Vm.Alloc(code ?? e.Code, pos, charId, npcId);
            r.State = st;
            _byState.AddOrUpdate(st, r);
            init?.Invoke(st);
            return Vm.Run(st);
        });
        return true;
    }

    /// <summary>run_script without a player (rid 0). Runs here; callers are on the NPC event actor.</summary>
    private void RunNpc(NpcState nd, int pos)
    {
        var r = new Running(nd.Id);
        Drive(r, () =>
        {
            var st = Vm.Alloc(nd.Entry.Code, pos, 0, nd.Id);
            r.State = st;
            _byState.AddOrUpdate(st, r);
            return Vm.Run(st);
        });
    }

    /// <summary>Runs one step of the script and handles what it waits for; steps that arrive meanwhile run after it.</summary>
    private void Drive(Running r, Func<RunResult> step)
    {
        if (r.InRun) { r.Deferred.Enqueue(step); return; }
        r.InRun = true;
        try
        {
            var next = step;
            while (true)
            {
                RunResult result;
                try { result = next(); }
                catch (Exception ex)
                {
                    _log($"npc script {r.NpcId}: {ex}");
                    result = new RunResult(RunStatus.Ended);
                }
                After(r, result);
                if (!r.Deferred.TryDequeue(out var more)) break;
                next = more;
            }
        }
        finally { r.InRun = false; }
    }

    private void After(Running r, RunResult result)
    {
        switch (result.Status)
        {
            case RunStatus.Ended:
                DetachRid(r, dequeue: true);
                r.Ended = true;
                break;
            case RunStatus.Sleeping:
                var st = r.State!;
                if (st.Rid == 0) DetachRid(r, dequeue: true); // sleep: script_detach_rid, the player is free again
                Action? wake = null;
                wake = () =>
                {
                    lock (_gate)
                    {
                        if (r.SleepWake != wake) return; // awake ran this timer already (delete_timer)
                        r.SleepWake = null;
                        _sleeping.Remove(r);
                    }
                    if (!r.Ended) Drive(r, () => Vm.Resume(st)); // run_script_timer
                };
                lock (_gate)
                {
                    r.SleepWake = wake;
                    _sleeping.Add(r);
                }
                void Wake() => wake();
                if (st.Rid != 0) _scheduler.After(st.Rid, result.SleepMs, Wake);
                else _scheduler.AfterNpc(result.SleepMs, Wake);
                break;
            case RunStatus.Paused:
                break; // a command waits for the player (Await) and resumes the script
        }
    }

    /// <summary>script_detach_state: the player is no longer attached; nothing is sent. Then npc_event_dequeue.</summary>
    private void DetachRid(Running r, bool dequeue)
    {
        var charId = r.CharId;
        if (charId == 0) return;
        bool mine;
        lock (_gate)
        {
            mine = _byChar.GetValueOrDefault(charId) == r;
            if (mine) _byChar.Remove(charId);
            r.CharId = 0;
        }
        if (r.Dialog is { } d) _api.Dialog.Release(d.Context);
        r.Dialog = null;
        if (mine && dequeue) Dequeue(charId);
    }

    /// <summary>
    /// pc_close_npc's script part (pc.cpp:9735-9764): the player's script ends without running further, a sleeping
    /// one too; a script that is running right now (st->state RUN) is closed 500 ms later (pc_close_npc_timer,
    /// pc.cpp:9710-9718, 9737-9740), unless it ended meanwhile: rathena's timer then ends whatever script the player runs
    /// (code review R8-4c, deliberate difference). The dialog session itself is ended by the caller (Dialogs.Cancel).
    /// </summary>
    public void Close(int charId)
    {
        Running? r;
        lock (_gate) r = _byChar.GetValueOrDefault(charId);
        if (r is not null) Close(charId, r);
    }

    private void Close(int charId, Running r)
    {
        lock (_gate) if (_byChar.GetValueOrDefault(charId) != r) return;
        if (r.InRun)
        {
            _scheduler.After(charId, 500, () => Close(charId, r));
            return;
        }
        lock (_gate)
        {
            r.SleepWake = null; // the sleep timer finds SleepWake changed (delete_timer)
            _sleeping.Remove(r);
        }
        r.Ended = true;
        DetachRid(r, dequeue: false); // script_free_state: no npc_event_dequeue
    }

    /// <summary>sd->npc_id != 0: the player runs a script with a player attached.</summary>
    public bool IsBusy(int charId) { lock (_gate) return _byChar.ContainsKey(charId); }

    /// <summary>sd->npc_id: the NPC whose script the player runs with a dialog, 0 for none.</summary>
    public int TalkingTo(int charId) { lock (_gate) return _byChar.TryGetValue(charId, out var r) ? r.NpcId : 0; }

    /// <summary>
    /// What the host does when a script touches a dynamic NPC (nd-&gt;dynamicnpc.last_interaction = gettick()): a dialog
    /// step, close and end (Host/NpcSetup.cs points it at GameWorld.NpcInteracted).
    /// </summary>
    public Action<int>? Interacted { get; set; }

    public void NpcInteracted(int npcId) => Interacted?.Invoke(npcId);

    public NpcDialog? Dialog(ScriptState st)
    {
        if (st.Rid == 0) return null;
        lock (_gate)
        {
            if (!_byChar.TryGetValue(st.Rid, out var r)) return null;
            return r.State is null || r.State == st ? r.Dialog : null;
        }
    }

    public void Await<T>(ScriptState st, ValueTask<T> task, Action<T> resume)
    {
        if (!_byState.TryGetValue(st, out var r))
        {
            lock (_gate) r = _byChar.GetValueOrDefault(st.Rid);
            if (r is null) { st.State = ScriptRunState.End; return; }
        }
        var charId = r.CharId != 0 ? r.CharId : st.Rid;
        task.AsTask().ContinueWith(t =>
        {
            _scheduler.Post(charId, () =>
            {
                if (r.Ended) return;
                NpcInteracted(r.NpcId); // npc_scriptcont: a dynamic NPC's last_interaction (npc.cpp:2322-2324)
                Drive(r, () =>
                {
                    if (t.IsCompletedSuccessfully) resume(t.Result);
                    else
                    {
                        _log($"npc script {r.NpcId}: {t.Exception?.GetBaseException().Message}");
                        st.State = ScriptRunState.End;
                    }
                    return Vm.Run(st); // npc_scriptcont: run_script_main(sd->st)
                });
            });
        }, TaskContinuationOptions.ExecuteSynchronously);
    }

    /// <summary>
    /// attachrid: the script's player becomes charId (script_detach_rid, st->rid = rid, script_attach_state).
    /// A free player gets a dialog session; a busy one (force) is attached without one. False when offline or
    /// busy without force.
    /// </summary>
    public bool AttachRid(ScriptState st, int charId, bool force)
    {
        if (!IsAttached(charId)) return false;
        var busy = IsBusy(charId);
        if (busy && !force) return false;
        if (!_byState.TryGetValue(st, out var r)) return false;
        DetachRid(r, dequeue: true);
        st.Rid = charId;
        if (busy) return true;
        var open = _api.Dialog.Open(new CallContext(Caller.Npc(r.NpcId), charId), r.NpcId);
        if (!open.Ok) return true;
        lock (_gate)
        {
            r.CharId = charId;
            r.Dialog = new NpcDialog(r.NpcId, charId, open.Value);
            _byChar[charId] = r;
        }
        return true;
    }

    /// <summary>detachrid / script_detach_rid.</summary>
    public void DetachRid(ScriptState st)
    {
        if (st.Rid == 0) return;
        if (_byState.TryGetValue(st, out var r)) DetachRid(r, dequeue: true);
        st.Rid = 0;
    }

    /// <summary>The character id of an online account, 0 when not online (map_id2sd(account id)).</summary>
    public int CharOfAccount(int accountId)
    {
        if (accountId <= 0) return 0;
        return _api.Player.CharOfAccount(new CallContext(Caller.System), accountId) is { Ok: true } r ? r.Value : 0;
    }

    /// <summary>The account id of an online character, 0 when offline.</summary>
    public int AccountOf(int charId) => AccountOfChar(charId);

    // ------------------------------------------------------------------ IScriptHost

    public bool Reopen(ScriptState st)
    {
        if (Dialog(st) is not { } d) return false;
        var open = _api.Dialog.Open(new CallContext(Caller.Npc(d.NpcId), d.CharId), d.NpcId);
        if (!open.Ok) return false;
        d.Session = open.Value;
        return true;
    }

    public CallContext Context(ScriptState st) =>
        Dialog(st) is { } d ? d.Context : new CallContext(Caller.Npc(st.Oid), st.Rid);

    /// <summary>map_id2sd: the character is online.</summary>
    public bool IsAttached(int rid) => rid != 0 && _api.Player.Get(new CallContext(Caller.System), rid).Ok;

    public long Random(long min, long max)
    {
        if (min > max) (min, max) = (max, min); // rnd_value swaps
        lock (_random) return max == long.MaxValue ? _random.NextInt64(min, max) : _random.NextInt64(min, max + 1);
    }

    public void Log(string message) => _log(message);

    public long? ReadParam(int rid, int type)
    {
        if (type is SpKilledGid or SpKillerRid or SpKilledRid)
        {
            if (!IsAttached(rid)) return null;
            lock (_gate) return _params.GetValueOrDefault((rid, type));
        }
        return PlayerParams.Read(_api, rid, type);
    }

    public bool WriteParam(int rid, int type, long value)
    {
        if (type is SpKilledGid or SpKillerRid or SpKilledRid)
        {
            if (!IsAttached(rid)) return false;
            SetKillParam(rid, type, (int)value);
            return true;
        }
        return PlayerParams.Write(_api, rid, type, value);
    }
}
