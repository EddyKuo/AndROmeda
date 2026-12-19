// Ported from rathena src/map/script.cpp:4919-4946 (BUILDIN_FUNC(mes)) (commit 1c33058), GPL-3.0.
// clif_scriptmes goes through Game API Dialog.Say. When the dialog was closed under the script
// (the player warped, died or left) the script ends; rathena keeps sending to a closed window.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>mes "&lt;message&gt;"{,"&lt;message&gt;",...};</summary>
public sealed class Mes : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mes"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        // parse multiple lines as they exist
        for (var i = 2; st.HasData(i); i++)
        {
            // send the message to the client
            if (!h.Api!.Dialog.Say(d.Context, new TextBytes(st.GetStr(i))).Ok)
            {
                st.State = ScriptRunState.End; // the dialog is gone
                return true;
            }
        }
        d.MesActive = true; // Invoking character has a NPC dialog box open.
        return true;
    }
}
