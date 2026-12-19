// Ported from rathena src/map/script.cpp:20361-20388 (BUILDIN_FUNC(sleep)) (commit 1c33058), GPL-3.0.
// The wait itself is not a timer here: RunResult says Sleeping and the caller calls
// ScriptVm.Resume when the time is up (§6.2). script_detach_rid only clears st->rid.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>sleep &lt;milli seconds&gt;;</summary>
public sealed class Sleep : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sleep"];

    public bool Run(ScriptState st)
    {
        if (st.SleepTick == 0)
        {
            // First call(by function call)
            var ticks = st.GetNum(2);
            if (ticks <= 0)
            {
                st.Vm.Host.Log($"buildin_sleep: negative or zero amount('{ticks}') of milli seconds is not supported");
                return false;
            }
            st.Rid = 0; // detach the player
            // sleep for the target amount of time
            st.State = ScriptRunState.RerunLine;
            st.SleepTick = ticks;
        }
        else
        {
            // Second call(by timer after sleeping time is over)
            st.State = ScriptRunState.Run;
            st.SleepTick = 0;
        }
        return true;
    }
}
