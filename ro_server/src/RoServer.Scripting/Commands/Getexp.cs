// Ported from rathena src/map/script.cpp:11142-11183 (BUILDIN_FUNC(getexp)) (commit 1c33058), GPL-3.0.
// The quest_exp_rate bonus, pc_gainexp and the homunculus share are the server's (Game API Unit.GainExp).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getexp &lt;base exp&gt;,&lt;job exp&gt;{,&lt;char id&gt;};</summary>
public sealed class Getexp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getexp"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getexp", out var cid)) return false;
        var baseExp = st.GetNum64(2);
        if (baseExp < 0)
        {
            h.Log("buildin_getexp: Called with negative base exp.");
            return false;
        }
        var jobExp = st.GetNum64(3);
        if (jobExp < 0)
        {
            h.Log("buildin_getexp: Called with negative job exp.");
            return false;
        }
        if (baseExp == 0 && jobExp == 0)
        {
            h.Log("buildin_getexp: Called with base and job exp 0.");
            return false;
        }
        h.Api!.Unit.GainExp(UnitCommand.For(st, cid), baseExp, jobExp);
        return true;
    }
}
