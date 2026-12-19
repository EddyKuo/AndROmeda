// Ported from rathena src/map/script.cpp:20394-20432 (BUILDIN_FUNC(sleep2)) (commit 1c33058), GPL-3.0.
// See Sleep.cs: the caller resumes the state; the player stays attached.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>sleep2(&lt;milli seconds&gt;)</summary>
public sealed class Sleep2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sleep2"];

    public bool Run(ScriptState st)
    {
        if (st.SleepTick == 0)
        {
            // First call(by function call)
            var ticks = st.GetNum(2);
            if (ticks <= 0)
            {
                st.Vm.Host.Log($"buildin_sleep2: negative or zero amount('{ticks}') of milli seconds is not supported");
                return false;
            }
            if (!st.Vm.Host.IsAttached(st.Rid))
            {
                st.Vm.Host.Log("buildin_sleep2: no unit is attached");
                return false;
            }
            // sleep for the target amount of time
            st.State = ScriptRunState.RerunLine;
            st.SleepTick = ticks;
        }
        else if (!st.Vm.Host.IsAttached(st.Rid))
        {
            // The unit is not attached anymore - terminate the script
            st.Rid = 0;
            st.State = ScriptRunState.End;
        }
        else
        {
            // The unit is still attached - continue the script
            st.State = ScriptRunState.Run;
            st.SleepTick = 0;
        }
        return true;
    }
}
