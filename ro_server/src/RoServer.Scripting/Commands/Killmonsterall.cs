// Ported from rathena src/map/script.cpp:11521-11550 (buildin_killmonsterall_sub_strip, buildin_killmonsterall_sub,
// BUILDIN_FUNC(killmonsterall)) (commit 1c33058), GPL-3.0. The map walk is Game API Monster.KillEverything.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>killmonsterall "&lt;map name&gt;"{,&lt;type&gt;};</summary>
public sealed class Killmonsterall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["killmonsterall"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var runEvents = st.HasData(3) && st.GetNum(3) == 1;
        h.Api!.Monster.KillEverything(NpcCommand.Ctx(st), mapname, runEvents);
        return true;
    }
}
