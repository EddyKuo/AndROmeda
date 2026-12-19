// Ported from rathena src/map/script.cpp:5027-5046 (BUILDIN_FUNC(close2)) (commit 1c33058), GPL-3.0.
// Game API Dialog.CloseButton shows the button; the session stays open so commands after it
// (cutin "",255 and the like) still reach the player. A cancelled dialog ends the script.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>close2;</summary>
public sealed class Close2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["close2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        st.State = ScriptRunState.Stop;
        d.MesActive = false;
        h.Await(st, h.Api!.Dialog.CloseButton(d.Context), r =>
        {
            if (!r.Ok) st.State = ScriptRunState.End;
        });
        return true;
    }
}
