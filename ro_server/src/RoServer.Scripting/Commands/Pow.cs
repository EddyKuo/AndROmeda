// Ported from rathena src/map/script.cpp:17975-17983 (BUILDIN_FUNC(pow)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>pow(&lt;number&gt;,&lt;power&gt;)</summary>
public sealed class Pow : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["pow"];

    public bool Run(ScriptState st)
    {
        double a = st.GetNum(2), b = st.GetNum(3);
        st.PushInt(MathCast.CInt(Math.Pow(a, b)));
        return true;
    }
}
