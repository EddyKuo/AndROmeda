// Player event timers (addtimer / deltimer). Ported from rathena src/map/pc.cpp:11687-11760 (pc_eventtimer,
// pc_addeventtimer, pc_deleventtimer) and pc_cleareventtimer (commit 1c33058), GPL-3.0.
// Left out: pc_addeventtimercount (addtimercount).
namespace RoServer.Scripting.Runtime;

public sealed partial class NpcRuntime
{
    /// <summary>MAX_EVENTTIMER (map.hpp:74).</summary>
    public const int MaxEventTimer = 32;

    private sealed class EventTimer(string name) { public string Name { get; } = name; }

    private readonly Dictionary<int, List<EventTimer>> _eventTimers = [];

    /// <summary>pc_addeventtimer: false when the player already has MAX_EVENTTIMER timers.</summary>
    public bool AddEventTimer(int charId, int tick, string name)
    {
        var timer = new EventTimer(name);
        lock (_eventTimers)
        {
            var list = _eventTimers.TryGetValue(charId, out var l) ? l : _eventTimers[charId] = [];
            if (list.Count >= MaxEventTimer) return false;
            list.Add(timer);
        }
        _scheduler.After(charId, Math.Max(0, tick), () =>
        {
            // pc_eventtimer: only a timer that was not deleted runs npc_event(sd, name, 0)
            lock (_eventTimers)
                if (!_eventTimers.TryGetValue(charId, out var list) || !list.Remove(timer)) return;
            Guard(() => RunEvent(charId, name, 0));
        });
        return true;
    }

    /// <summary>pc_deleventtimer: the first timer with this event name; false when there is none.</summary>
    public bool DelEventTimer(int charId, string name)
    {
        lock (_eventTimers)
        {
            if (!_eventTimers.TryGetValue(charId, out var list)) return false;
            var i = list.FindIndex(t => t.Name == name);
            if (i < 0) return false; // not found
            list.RemoveAt(i);
            return true;
        }
    }

    /// <summary>pc_cleareventtimer: the player's timers go when the player leaves.</summary>
    private void ClearEventTimers(int charId)
    {
        lock (_eventTimers) _eventTimers.Remove(charId);
    }
}
