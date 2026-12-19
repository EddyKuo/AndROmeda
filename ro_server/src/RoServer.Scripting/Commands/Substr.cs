// Ported from rathena src/map/script.cpp:17242-17260 (BUILDIN_FUNC(substr)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>substr("&lt;string&gt;",&lt;start&gt;,&lt;end&gt;): the bytes start..end inclusive, "" when out of range.</summary>
public sealed class Substr : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["substr"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var start = st.GetNum(3);
        var end = st.GetNum(4);
        if (start >= 0 && end < str.Length && start <= end) st.PushStr(str[start..(end + 1)]);
        else st.PushStr([]);
        return true;
    }
}
