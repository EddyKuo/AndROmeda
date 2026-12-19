// Ported from rathena src/map/script.cpp:4990-5025 (BUILDIN_FUNC(close)) and
// src/map/npc.cpp:2304-2380 npc_scriptcont (CLOSE -> END) (commit 1c33058), GPL-3.0.
// The close button comes from Game API Dialog.Close; the script ends when it is pressed.
// close3 also clears the cutin then (npc.cpp:2336-2343 npc_scriptcont, clear_cutin): it uses
// Dialog.CloseButton so the session is still open for the cutin. A dynamic NPC notes the interaction (script.cpp:5001-5005).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>close; close3;</summary>
public sealed class Close : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["close", "close3"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        h.NpcInteracted(st.Oid); // nd->dynamicnpc.last_interaction = gettick()
        if (!d.MesActive)
        {
            st.State = ScriptRunState.End; // Keep backwards compatibility.
            h.Log($"buildin_close: Incorrect use of '{st.FuncName}' command!");
        }
        else
        {
            st.State = ScriptRunState.Close;
            d.MesActive = false;
        }
        var api = h.Api!;
        if (st.FuncName != "close3")
        {
            var wait = api.Dialog.Close(d.Context);
            if (st.State == ScriptRunState.Close)
                h.Await(st, wait, _ => st.State = ScriptRunState.End); // npc_scriptcont: CLOSE -> END
            return true;
        }
        var button = api.Dialog.CloseButton(d.Context);
        if (st.State == ScriptRunState.Close)
            h.Await(st, button, r =>
            {
                st.State = ScriptRunState.End; // npc_scriptcont: CLOSE -> END
                if (r.Ok) api.Dialog.Cutin(d.Context, new TextBytes([]), 255); // if (sd->st->clear_cutin) clif_cutin(*sd, "", 255)
            });
        return true;
    }
}
