// Ported from rathena src/map/script.cpp:11751-11787 (BUILDIN_FUNC(startnpctimer)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>startnpctimer {"&lt;NPC name&gt;"} {,&lt;Attach Flag&gt;} | {&lt;Attach Flag&gt;};</summary>
public sealed class Startnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["startnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var npcId = Initnpctimer.NpcAndFlag(st, rt, out var flag);
        if (npcId == 0 || rt.Npc(npcId) is null) return true;
        var attach = 0;
        if (flag != 0)
        {
            if (!st.Vm.Rid2Sd(st, "buildin_startnpctimer")) return true;
            attach = st.Rid;
        }
        rt.StartNpcTimer(npcId, attach);
        return true;
    }
}
