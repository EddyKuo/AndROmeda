// What the NPC runtime does for instances (memorial dungeons).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:4761-4783 npc_instanceinit / npc_instancedestroy (run_script(script, ev->pos, 0, nd->id))
//  - src/map/npc.cpp:4740-4755 (npc_duplicate4instance via npc_parse_duplicate: the copy shares the source's
//    script and labels; nd->instance_id is set for "INSTANCING")
//  - src/map/script.cpp:21650-21662 script_instancegetid with IM_NONE (the instance of st->oid)
//  - src/map/script.cpp:4186-4198 run_script and 4482-4520 the sleep timer at the end of run_script_main
//  - src/map/npc.cpp:3444-3454 npc_unload_ev and 3476-3540 npc_unload (the events of the NPC leave ev_db, its
//    player-attached timers and its own timer are deleted)
//
// A label runs with no player attached on the NPC event actor, like OnInit (RunNpc).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed partial class NpcRuntime
{
    /// <summary>script_instancegetid(st, IM_NONE): the instance of the NPC running the script ('name variables).</summary>
    public int InstanceOf(ScriptState st)
    {
        if (st.Oid == 0) return 0;
        var r = _api.Instance.OfNpc(new CallContext(Caller.Npc(st.Oid)), st.Oid);
        return r.Ok ? r.Value : 0;
    }

    /// <summary>
    /// run_script(script, label, 0, npcId): runs a label of the NPC without a player (OnInstanceInit,
    /// OnInstanceDestroy) on the NPC event actor, after the current job. False when the NPC or the label does not exist.
    /// </summary>
    public bool RunDetached(int npcId, string label)
    {
        NpcState? nd;
        lock (_gate) nd = _npcs.GetValueOrDefault(npcId);
        var l = nd?.Entry.Code.FindLabel(label);
        if (nd is null || l is null) return false;
        _scheduler.PostNpc(() => RunNpc(nd, l.Pos));
        return true;
    }

    /// <summary>
    /// npc_unload: the NPC no longer runs (the copies of a destroyed instance, an unloaded duplicate_dynamic NPC). Its
    /// timers are cancelled and its events leave ev_db (npc_unload_ev), so OnTimer labels stop and the NPCE_* lists are
    /// read again (npc_read_event_script after the unload).
    /// </summary>
    public void Unregister(int npcId)
    {
        lock (_gate)
        {
            if (!_npcs.Remove(npcId, out var e)) return;
            if (_byExName.TryGetValue(e.Entry.ExName, out var id) && id == npcId) _byExName.Remove(e.Entry.ExName);
            // delete_timer(nd->u.scr.timerid) and every sd->npc_timer_id of this NPC (npc.cpp:3522-3542)
            if (e.Pending is { } pending) pending.Cancelled = true;
            e.Pending = null;
            e.TimerTick = 0;
            foreach (var (rid, ted) in _charTimer.Where(kv => kv.Value.Npc == e).ToList())
            {
                ted.Cancelled = true;
                _charTimer.Remove(rid);
            }
            // ev_db->foreach(ev_db, npc_unload_ev, nd->exname): only this NPC's events (a later NPC that took over the
            // name keeps its own)
            if (_events.RemoveWhere(ev => ev.Npc == e) > 0) _eventsRead = false;
            foreach (var (key, list) in _eventsNoCase.ToList())
                if (list.RemoveAll(ev => ev.Npc == e) > 0 && list.Count == 0) _eventsNoCase.Remove(key);
        }
    }

    /// <summary>instance_destroy: frees the instance's ' variables.</summary>
    public void DropInstance(int instanceId) => (Variables as ScriptVariables)?.DropInstance(instanceId);
}
