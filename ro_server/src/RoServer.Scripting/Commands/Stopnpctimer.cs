// Ported from rathena src/map/script.cpp:11789-11819 (BUILDIN_FUNC(stopnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>stopnpctimer {"&lt;NPC name&gt;"} {,&lt;Detach Flag&gt;} | {&lt;Detach Flag&gt;};</summary>
public sealed class Stopnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["stopnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var npcId = Initnpctimer.NpcAndFlag(st, rt, out var flag);
        if (npcId == 0 || rt.Npc(npcId) is null) return true;
        rt.StopNpcTimer(npcId, flag != 0);
        return true;
    }
}
