// NPC timers (OnTimer<ms> labels) on the game clock.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:1469-1530 npc_timerevent, 1534-1586 npc_timerevent_start, 1590-1630 npc_timerevent_stop,
//    1638-1696 npc_timerevent_quit, 1703-1716 npc_gettimerevent_tick, 1721-1743 npc_settimerevent_tick
//
// A timer without a player runs on the NPC event actor (AfterNpc); a timer attached to a player
// (sd->npc_timer_id) runs on that player's map actor (After). Timers are not deleted from the actor's
// heap: delete_timer marks the pending timer_event_data cancelled and the callback does nothing.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed partial class NpcRuntime
{
    private void ScheduleTimer(TimerEventData ted, long due)
    {
        var ms = (int)Math.Clamp(due - _scheduler.NowMs, 0, int.MaxValue);
        if (ted.Rid != 0) _scheduler.After(ted.Rid, ms, () => TimerEvent(ted));
        else _scheduler.AfterNpc(ms, () => TimerEvent(ted));
    }

    /// <summary>npc_timerevent: run the next OnTimer label and arrange the one after it.</summary>
    private void TimerEvent(TimerEventData ted)
    {
        if (ted.Cancelled) return;
        if (ted.Rid != 0 && !IsAttached(ted.Rid))
        {
            _log("npc_timerevent: Attached player not found.");
            lock (_gate)
                if (_charTimer.GetValueOrDefault(ted.Rid) == ted) _charTimer.Remove(ted.Rid);
            return;
        }
        var nd = ted.Npc;
        int oldRid, pos, runRid;
        long oldTimer, oldTick;
        var tick = _scheduler.NowMs;
        lock (_gate)
        {
            if (ted.Cancelled) return;
            if (_npcs.GetValueOrDefault(nd.Id) != nd) return; // unloaded (npc_unload deleted the timer)
            // These stuffs might need to be restored.
            oldRid = nd.Rid;
            oldTick = nd.TimerTick;
            oldTimer = nd.Timer;
            // Set the values of the timer
            nd.Rid = ted.Rid; // attached rid
            nd.TimerTick = tick; // current time tick
            nd.Timer = ted.Time; // total time from beginning to now
            // Locate the event
            pos = nd.TimerEvents[ted.Next].Pos;
            // Arrange for the next event
            ted.Next++;
            if (nd.TimerEvents.Count > ted.Next)
            {
                var next = nd.TimerEvents[ted.Next].Timer - nd.TimerEvents[ted.Next - 1].Timer;
                ted.Time += next;
                ScheduleTimer(ted, tick + next);
            }
            else if (ted.Rid != 0) _charTimer.Remove(ted.Rid);
            else nd.Pending = null;
            runRid = nd.Rid;
        }
        // Run the script
        if (runRid != 0)
        {
            if (!Start(nd.Id, runRid, pos)) _log($"npc_timerevent: {nd.Entry.ExName}: the attached player runs another script, event skipped");
        }
        else RunNpc(nd, pos);
        lock (_gate)
        {
            nd.Rid = oldRid; // Attached-rid should be restored anyway.
            if (ted.Rid != 0)
            {
                // Restore previous data, only if this timer is a player-attached one.
                nd.Timer = oldTimer;
                nd.TimerTick = oldTick;
            }
        }
    }

    /// <summary>npc_timerevent_start: start or resume the NPC's timer. 1 when the attached player is gone.</summary>
    private int TimerStart(NpcState nd)
    {
        var tick = _scheduler.NowMs;
        int rid;
        lock (_gate) rid = nd.Rid;
        var sd = rid > 0 && IsAttached(rid) ? rid : 0;
        if (rid > 0 && sd == 0)
        {
            // Failed to attach timer to this player.
            _log("npc_timerevent_start: Attached player not found!");
            return 1;
        }
        lock (_gate)
        {
            // Check if there is an OnTimer Event
            var j = nd.TimerEvents.FindIndex(t => t.Timer > nd.Timer);
            if (j < 0) j = nd.TimerEvents.Count;
            // Check if timer is already started.
            if (sd != 0)
            {
                if (_charTimer.ContainsKey(sd)) return 0;
            }
            else if (nd.Pending is not null || nd.TimerTick != 0) return 0;

            if (j < nd.TimerEvents.Count)
            {
                // Arrange for the next event
                var ted = new TimerEventData(nd) { Next = j, Time = nd.TimerEvents[j].Timer };
                var next = nd.TimerEvents[j].Timer - nd.Timer;
                if (sd != 0)
                {
                    ted.Rid = sd; // Attach only the player if attachplayerrid was used.
                    _charTimer[sd] = ted;
                }
                else
                {
                    ted.Rid = 0;
                    nd.TimerTick = tick; // Set when timer is started
                    nd.Pending = ted;
                }
                ScheduleTimer(ted, tick + next);
            }
            else if (sd == 0) nd.TimerTick = tick;
        }
        return 0;
    }

    /// <summary>npc_timerevent_stop. 1 when the attached player is gone.</summary>
    private int TimerStop(NpcState nd)
    {
        int rid;
        lock (_gate) rid = nd.Rid;
        var sd = rid != 0 && IsAttached(rid) ? rid : 0;
        if (rid != 0 && sd == 0)
        {
            _log("npc_timerevent_stop: Attached player not found!");
            return 1;
        }
        lock (_gate)
        {
            var pending = sd != 0 ? _charTimer.GetValueOrDefault(sd) : nd.Pending;
            if (pending is null && (sd != 0 || nd.TimerTick == 0)) return 0; // Nothing to stop
            // Delete timer
            if (pending is not null)
            {
                pending.Cancelled = true;
                if (sd != 0) _charTimer.Remove(sd);
                else nd.Pending = null;
            }
            if (sd == 0 && nd.TimerTick != 0)
            {
                nd.Timer += _scheduler.NowMs - nd.TimerTick; // the time that has passed since the beginning of the timers
                nd.TimerTick = 0; // Set 'tick' to zero so that we know it's off.
            }
        }
        return 0;
    }

    /// <summary>npc_timerevent_quit: a player with an attached NPC timer leaves; OnTimerQuit runs for them.</summary>
    private void TimerEventQuit(int charId)
    {
        TimerEventData? ted;
        lock (_gate)
        {
            if (!_charTimer.Remove(charId, out ted)) return;
            ted.Cancelled = true;
        }
        var nd = ted.Npc;
        EventData? ev;
        lock (_gate) ev = _events.TryGet(CType.Bytes(Truncate($"{nd.Entry.ExName}::OnTimerQuit")), out var e) ? e : null;
        if (ev is not null && ev.Npc != nd)
        {
            _log($"npc_timerevent_quit: Unable to execute \"OnTimerQuit\", two NPCs have the same event name [{ev.Name}]!");
            ev = null;
        }
        if (ev is null) return;
        int oldRid;
        long oldTimer, oldTick;
        lock (_gate)
        {
            oldRid = nd.Rid == charId ? 0 : nd.Rid; // Detach rid if the last attached player logged off.
            oldTick = nd.TimerTick;
            oldTimer = nd.Timer;
            nd.Rid = charId;
            nd.TimerTick = _scheduler.NowMs;
            nd.Timer = ted.Time;
        }
        // The player is leaving: the label runs without a dialog session.
        RunNpcAs(nd, ev.Pos, charId);
        lock (_gate)
        {
            nd.Rid = oldRid;
            nd.Timer = oldTimer;
            nd.TimerTick = oldTick;
        }
    }

    /// <summary>run_script(script, pos, rid, oid) for a player who cannot get a dialog (logging out).</summary>
    private void RunNpcAs(NpcState nd, int pos, int charId)
    {
        var r = new Running(nd.Id);
        Drive(r, () =>
        {
            var st = Vm.Alloc(nd.Entry.Code, pos, charId, nd.Id);
            r.State = st;
            _byState.AddOrUpdate(st, r);
            return Vm.Run(st);
        });
    }

    /// <summary>npc_gettimerevent_tick: the timer's value; a stopped timer keeps the stopped time.</summary>
    private long TimerTickOf(NpcState nd)
    {
        lock (_gate)
        {
            var tick = nd.Timer; // The last time it's active(start, stop or event trigger)
            if (nd.TimerTick != 0) tick += _scheduler.NowMs - nd.TimerTick; // It's a running timer
            return tick;
        }
    }

    /// <summary>npc_settimerevent_tick: set the value of a running or stopped timer.</summary>
    private void TimerSet(NpcState nd, long newtimer)
    {
        int oldRid;
        bool flag;
        lock (_gate)
        {
            oldRid = nd.Rid;
            nd.Rid = 0;
            // Check if timer is started
            flag = nd.Pending is not null || nd.TimerTick != 0;
        }
        if (flag) TimerStop(nd);
        lock (_gate) nd.Timer = newtimer;
        if (flag) TimerStart(nd);
        lock (_gate) nd.Rid = oldRid;
    }

    // ------------------------------------------------------------------ what the timer commands call

    private NpcState? TimerNpc(int npcId) { lock (_gate) return _npcs.GetValueOrDefault(npcId); }

    /// <summary>initnpctimer: attach (charId above 0) or keep the attached player, reset to 0 and start.</summary>
    public bool InitNpcTimer(int npcId, int attachCharId)
    {
        if (TimerNpc(npcId) is not { } nd) return false;
        lock (_gate)
        {
            if (attachCharId > 0) nd.Rid = attachCharId;
            nd.TimerTick = 0;
        }
        TimerSet(nd, 0);
        TimerStart(nd);
        return true;
    }

    /// <summary>startnpctimer.</summary>
    public bool StartNpcTimer(int npcId, int attachCharId)
    {
        if (TimerNpc(npcId) is not { } nd) return false;
        if (attachCharId > 0) lock (_gate) nd.Rid = attachCharId;
        TimerStart(nd);
        return true;
    }

    /// <summary>stopnpctimer: detach first when asked.</summary>
    public bool StopNpcTimer(int npcId, bool detach)
    {
        if (TimerNpc(npcId) is not { } nd) return false;
        if (detach) lock (_gate) nd.Rid = 0;
        TimerStop(nd);
        return true;
    }

    /// <summary>getnpctimer type 0 (tick), 1 (running), 2 (number of OnTimer labels). Null for an unknown NPC.</summary>
    public long? GetNpcTimer(int npcId, int type)
    {
        if (TimerNpc(npcId) is not { } nd) return null;
        switch (type)
        {
            case 0: return TimerTickOf(nd);
            case 1:
                {
                    int rid;
                    lock (_gate) rid = nd.Rid;
                    if (rid != 0)
                    {
                        if (!IsAttached(rid))
                        {
                            _log("buildin_getnpctimer: Attached player not found!");
                            return 0;
                        }
                        lock (_gate) return _charTimer.ContainsKey(rid) ? 1 : 0;
                    }
                    lock (_gate) return nd.Pending is not null ? 1 : 0;
                }
            case 2: lock (_gate) return nd.TimerEvents.Count;
            default: return 0;
        }
    }

    /// <summary>setnpctimer.</summary>
    public bool SetNpcTimer(int npcId, long tick)
    {
        if (TimerNpc(npcId) is not { } nd) return false;
        TimerSet(nd, tick);
        return true;
    }

    /// <summary>attachnpctimer / detachnpctimer (charId 0): u.scr.rid.</summary>
    public bool AttachNpcTimer(int npcId, int charId)
    {
        if (TimerNpc(npcId) is not { } nd) return false;
        lock (_gate) nd.Rid = charId;
        return true;
    }
}
