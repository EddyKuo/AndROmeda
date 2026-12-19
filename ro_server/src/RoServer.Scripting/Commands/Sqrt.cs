// Ported from rathena src/map/script.cpp:17966-17973 (BUILDIN_FUNC(sqrt)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>sqrt(&lt;number&gt;)</summary>
public sealed class Sqrt : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sqrt"];

    public bool Run(ScriptState st)
    {
        double i = st.GetNum(2);
        st.PushInt(MathCast.CInt(Math.Sqrt(i)));
        return true;
    }
}
