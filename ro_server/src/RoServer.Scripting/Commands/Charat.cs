// Ported from rathena src/map/script.cpp:17119-17131 (BUILDIN_FUNC(charat)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>charat(&lt;string&gt;,&lt;index&gt;): one byte as a string.</summary>
public sealed class Charat : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["charat"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var pos = st.GetNum(3);
        if (pos >= 0 && pos < str.Length) st.PushStr([str[pos]]);
        else st.PushConstStr([]);
        return true;
    }
}
