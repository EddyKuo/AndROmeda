// Ported from rathena src/map/script.cpp:11598-11611 (BUILDIN_FUNC(doevent)) (commit 1c33058), GPL-3.0.
// npc_event(sd, event, 0): queued while the player is in this script, so it runs when this one ends.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>doevent "&lt;NPC object name&gt;::&lt;event label&gt;";</summary>
public sealed class Doevent : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["doevent"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_doevent")) return true;
        var ev = st.GetLatin1(2);
        Donpcevent.CheckEvent(st, ev);
        rt.RunEvent(st.Rid, ev, 0);
        return true;
    }
}
