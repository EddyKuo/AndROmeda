// Ported from rathena src/map/script.cpp:10862-10887 (BUILDIN_FUNC(gettimetick)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>gettimetick(&lt;type&gt;)</summary>
public sealed class Gettimetick : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gettimetick"];

    public bool Run(ScriptState st)
    {
        switch (st.GetNum(2))
        {
            case 2:
                // the number of seconds elapsed since 00:00 hours, Jan 1, 1970 UTC
                st.PushInt((int)st.Vm.Host.Clock.WallClock.GetUtcNow().ToUnixTimeSeconds());
                break;
            case 1:
                {
                    // Second Ticks: 0-86399, 00:00:00-23:59:59
                    var t = Gettime.Now(st);
                    st.PushInt(t.Hour * 3600 + t.Minute * 60 + t.Second);
                    break;
                }
            default:
                // System Ticks (script_pushint of a t_tick: truncated to int32)
                st.PushInt(unchecked((int)st.Vm.Host.Clock.TickMs));
                break;
        }
        return true;
    }
}
