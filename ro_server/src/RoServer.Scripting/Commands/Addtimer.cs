// Ported from rathena src/map/script.cpp BUILDIN_FUNC(addtimer) and BUILDIN_FUNC(deltimer) (the event timers of the
// attached player, pc_addeventtimer / pc_deleventtimer) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>addtimer &lt;ticks&gt;,"NPC::OnLabel";</summary>
public sealed class Addtimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["addtimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true; // script_rid2sd
        var tick = st.GetNum(2);
        var ev = st.GetLatin1(3);
        Donpcevent.CheckEvent(st, ev);
        if (!rt.AddEventTimer(st.Rid, tick, ev))
        {
            rt.Log($"buildin_addtimer: Event timer is full, can't add new event timer. (cid:{st.Rid} timer:{ev})");
            return false;
        }
        return true;
    }
}

/// <summary>deltimer "NPC::OnLabel";</summary>
public sealed class Deltimer : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["deltimer"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true;
        var ev = st.GetLatin1(2);
        Donpcevent.CheckEvent(st, ev);
        rt.DelEventTimer(st.Rid, ev);
        return true;
    }
}
