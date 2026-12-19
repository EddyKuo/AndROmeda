// Ported from rathena src/map/script.cpp:11446-11519 (buildin_killmonster_sub_strip, buildin_killmonster_sub,
// BUILDIN_FUNC(killmonster)) (commit 1c33058), GPL-3.0. The map walk is Game API Monster.KillScripted.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>killmonster "&lt;map name&gt;","&lt;event label&gt;"{,&lt;type&gt;};</summary>
public sealed class Killmonster : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["killmonster"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var ev = st.GetLatin1(3);
        var allflag = ev == "All";
        if (!allflag) Donpcevent.CheckEvent(st, ev);
        var runEvents = st.HasData(4) && st.GetNum(4) == 1;
        h.Api!.Monster.KillScripted(NpcCommand.Ctx(st), mapname, allflag ? null : ev, runEvents); // an unknown map does nothing
        return true;
    }
}
