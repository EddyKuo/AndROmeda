// The dialog side of one running NPC script and what dialog commands ask the runtime for.
// The fields mirror map_session_data / script_state members that rathena's dialog
// buildins use (src/map/pc.hpp: npc_menu, npc_amount, npc_str, state.menu_or_input;
// src/map/script.hpp: mes_active). Written for ro_server.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed class NpcDialog(int npcId, int charId, long session)
{
    public int NpcId { get; } = npcId;
    public int CharId { get; } = charId;
    /// <summary>The Game API dialog session (sd->npc_id while the script runs).</summary>
    public long Session { get; set; } = session;
    public CallContext Context => new(Caller.Npc(NpcId), CharId, Session);

    /// <summary>st->mes_active: a dialog window is open.</summary>
    public bool MesActive { get; set; }
    /// <summary>sd->state.menu_or_input: the command waits for (or got) the player's answer and runs again.</summary>
    public bool MenuOrInput { get; set; }
    /// <summary>sd->npc_menu: number of options shown, then the option picked (0xff cancel).</summary>
    public int NpcMenu { get; set; }
    /// <summary>sd->npc_amount: the number typed.</summary>
    public int NpcAmount { get; set; }
    /// <summary>sd->npc_str: the text typed.</summary>
    public byte[] NpcStr { get; set; } = [];
    /// <summary>sd->state.callshop: callshop opened a shop window, so end does not close the dialog (script.cpp:10513-10517).</summary>
    public bool CallShop { get; set; }
}

/// <summary>What the dialog and NPC commands need besides IScriptHost (implemented by NpcRuntime).</summary>
public interface INpcScriptHost : IScriptHost
{
    /// <summary>The dialog of the script, null when it has no attached player.</summary>
    NpcDialog? Dialog(ScriptState st);

    /// <summary>
    /// The command stopped the script (STOP, CLOSE or RERUNLINE) and waits for the player. When the task
    /// finishes, <paramref name="resume"/> gets its result on the player's map queue and sets st.State;
    /// then the runtime runs the script again (npc_scriptcont). Never blocks.
    /// </summary>
    void Await<T>(ScriptState st, ValueTask<T> task, Action<T> resume);

    /// <summary>npc_name2id: the unit id of the NPC with this unique name, 0 when none.</summary>
    int FindNpc(string exName);

    /// <summary>
    /// The client closed the window (prompt cancel) but the script goes on with the player attached: opens a new
    /// dialog session for the next mes. False when the player cannot talk anymore.
    /// </summary>
    bool Reopen(ScriptState st);

    /// <summary>nd-&gt;dynamicnpc.last_interaction = gettick() when the NPC is a dynamic one (close, end, npc_scriptcont).</summary>
    void NpcInteracted(int npcId) { }
}

/// <summary>Helpers the command adapters share.</summary>
public static class NpcCommand
{
    /// <summary>The runtime of the script, or a script error when the host has none.</summary>
    public static INpcScriptHost? Host(ScriptState st)
    {
        if (st.Vm.Host is INpcScriptHost h && h.Api is not null) return h;
        st.Vm.Fail(st, $"buildin_{st.FuncName}: no game server attached to the script host.");
        return null;
    }

    /// <summary>
    /// Uses a Game API answer that may come from another actor (PRD §5.12): at once when it is there, else the
    /// script stops on this command (like next or sleep) and goes on with <paramref name="use"/> on its own queue
    /// when the answer arrives. The actor is never blocked. A host that cannot wait (item scripts) ends the script.
    /// The command's arguments are gone from the stack by then: read them before calling. <paramref name="use"/>
    /// returns what the command returns (false: "returned failure", reported when it ran later).
    /// </summary>
    public static bool Wait<T>(ScriptState st, INpcScriptHost h, ValueTask<T> task, Func<T, bool> use)
    {
        if (task.IsCompleted) return use(task.Result);
        st.State = Rathena.ScriptRunState.Stop;
        st.Waiting = true;
        h.Await(st, task, r =>
        {
            st.Waiting = false;
            st.State = Rathena.ScriptRunState.Run;
            if (use(r)) return;
            h.Log($"Script command '{st.FuncName}' returned failure."); // run_func (script.cpp:4134-4138)
            st.Vm.ReportSrc(st);
        });
        return true;
    }

    /// <summary>script_rid2sd plus the dialog: null (and the script ends) without an attached player.</summary>
    public static NpcDialog? Dialog(ScriptState st, INpcScriptHost h)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_" + st.FuncName)) return null;
        var d = h.Dialog(st);
        if (d is null) st.Vm.Fail(st, $"buildin_{st.FuncName}: the attached player has no dialog with this NPC.");
        return d;
    }

    /// <summary>
    /// clif_scriptclose (clif.cpp:2518) from a command that ends the script (end, delitem failing): the close button
    /// is shown and nothing waits for it. The runtime then detaches the player (script_detach_state, Dialog.Release),
    /// so the client's CZ_CLOSE_DIALOG finds no session and is dropped, like npc_scriptcont without sd->st.
    /// </summary>
    public static void ScriptClose(INpcScriptHost h, NpcDialog d) => _ = h.Api!.Dialog.CloseButton(d.Context).AsTask();

    /// <summary>
    /// The player behind an optional account id argument (script_accid2sd / script_mapid2sd): the attached
    /// player when the argument is missing. 0 when not found (an error is logged).
    /// </summary>
    public static int AccountArg(ScriptState st, INpcScriptHost h, int loc)
    {
        if (!st.HasData(loc))
        {
            if (!st.Vm.Rid2Sd(st, "buildin_" + st.FuncName)) return 0;
            return st.Rid;
        }
        var aid = st.GetNum(loc);
        var ctx = new CallContext(Caller.Npc(st.Oid));
        var online = h.Api!.Player.Online(ctx);
        if (online.Ok)
            foreach (var cid in online.Value!)
                if (h.Api.Player.Get(ctx, cid) is { Ok: true } p && p.Value!.AccountId == aid) return cid;
        h.Log($"buildin_{st.FuncName}: Player with account id '{aid}' is not found.");
        return 0;
    }

    /// <summary>The NPC runtime behind the script (events, timers, attachrid); a script error without one.</summary>
    public static NpcRuntime? Runtime(ScriptState st)
    {
        if (st.Vm.Host is NpcRuntime rt) return rt;
        st.Vm.Fail(st, $"buildin_{st.FuncName}: the script does not run in the NPC runtime.");
        return null;
    }

    /// <summary>A call made by the script's NPC for its attached player (no dialog session needed).</summary>
    public static CallContext Ctx(ScriptState st) => new(Caller.Npc(st.Oid), st.Rid);

    /// <summary>
    /// script_nick2sd: the player named by the string argument at loc, else the attached player (script_rid2sd).
    /// 0 when not found (an error is logged).
    /// </summary>
    public static int Nick2Sd(ScriptState st, INpcScriptHost h, int loc)
    {
        if (!st.HasData(loc))
            return st.Vm.Rid2Sd(st, "buildin_" + st.FuncName) ? st.Rid : 0;
        var name = CType.Latin1(st.GetStr(loc));
        if (h.Api!.Player.GetByName(Ctx(st), name) is { Ok: true, Value: { } p }) return p.CharId;
        h.Log($"buildin_{st.FuncName}: Player with nick '{name}' is not found.");
        return 0;
    }

    /// <summary>npc_name2id over every NPC (warps and shops too): its unit id, 0 when none.</summary>
    public static int NpcByName(ScriptState st, INpcScriptHost h, string exName) =>
        h.Api!.Npc.Find(Ctx(st), exName) is { Ok: true } r ? r.Value : 0;

    /// <summary>map_mapname2mapid: the map exists (loaded or not).</summary>
    public static bool MapExists(ScriptState st, INpcScriptHost h, string map) => h.Api!.World.GetMap(Ctx(st), map).Ok;
}
