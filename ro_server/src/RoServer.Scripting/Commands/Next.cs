// Ported from rathena src/map/script.cpp:4948-4970 (BUILDIN_FUNC(next)) and
// src/map/npc.cpp:2304-2380 npc_scriptcont (commit 1c33058), GPL-3.0.
// The script stops; Game API Dialog.Next shows the button and the runtime runs the script again
// when it is pressed. A cancelled dialog ends the script.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>next;</summary>
public sealed class Next : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["next"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var d = h.Dialog(st);
        if (d is null || !d.MesActive)
        {
            h.Log("buildin_next: There is no mes active.");
            return false;
        }
        if (NpcCommand.Dialog(st, h) is null) return true;
        st.State = ScriptRunState.Stop;
        h.Await(st, h.Api!.Dialog.Next(d.Context), r =>
        {
            if (!r.Ok) st.State = ScriptRunState.End;
        });
        return true;
    }
}
