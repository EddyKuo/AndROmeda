// Ported from rathena src/map/script.cpp:11710-11749 (BUILDIN_FUNC(initnpctimer)) (commit 1c33058), GPL-3.0.
// The timer is NpcRuntime.Timers.cs (npc_settimerevent_tick + npc_timerevent_start).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>initnpctimer {"&lt;NPC name&gt;"} {,&lt;Attach Flag&gt;} | {&lt;Attach Flag&gt;};</summary>
public sealed class Initnpctimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["initnpctimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var npcId = NpcAndFlag(st, rt, out var flag);
        if (npcId == 0 || rt.Npc(npcId) is null) return true;
        var attach = 0;
        if (flag != 0)
        {
            // Attach
            if (!st.Vm.Rid2Sd(st, "buildin_initnpctimer")) return true;
            attach = st.Rid;
        }
        rt.InitNpcTimer(npcId, attach);
        return true;
    }

    /// <summary>The (NPC, flag) arguments of initnpctimer / startnpctimer / stopnpctimer: name and flag, name, or flag.</summary>
    internal static int NpcAndFlag(ScriptState st, NpcRuntime rt, out int flag)
    {
        flag = 0;
        if (st.HasData(3))
        {
            // Two arguments: NPC name and attach flag.
            var id = rt.FindNpc(st.GetLatin1(2));
            flag = st.GetNum(3);
            return id;
        }
        if (st.HasData(2))
        {
            // Check if argument is numeric (flag) or string (npc name)
            if (st.IsString(2)) return rt.FindNpc(st.GetLatin1(2));
            flag = st.GetNum(2);
        }
        return st.Oid;
    }
}
