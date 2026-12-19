// Ported from rathena src/map/script.cpp:17064-17072 (BUILDIN_FUNC(getstrlen)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getstrlen(&lt;string&gt;): length in bytes.</summary>
public sealed class Getstrlen : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getstrlen"];

    public bool Run(ScriptState st)
    {
        st.PushInt(st.GetStr(2).Length);
        return true;
    }
}
