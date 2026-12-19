// Ported from rathena src/map/script.cpp:24701-24705 (BUILDIN_FUNC(cap_value)) and src/common/utils.hpp:20 (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>cap_value(&lt;value&gt;,&lt;min&gt;,&lt;max&gt;)</summary>
public sealed class CapValue : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["cap_value"];

    public bool Run(ScriptState st)
    {
        long a = st.GetNum64(2), min = st.GetNum64(3), max = st.GetNum64(4);
        st.PushInt(a >= max ? max : a <= min ? min : a); // cap_value macro
        return true;
    }
}
