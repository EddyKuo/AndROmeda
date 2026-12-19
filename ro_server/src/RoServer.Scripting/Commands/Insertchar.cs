// Ported from rathena src/map/script.cpp:17153-17174 (BUILDIN_FUNC(insertchar)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>insertchar(&lt;string&gt;,&lt;char&gt;,&lt;index&gt;): the first character of char inserted at index.</summary>
public sealed class Insertchar : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["insertchar"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var c = st.GetStr(3);
        // size_t index: a negative number wraps to a huge one, so it lands at the end ("index < 0" never holds)
        var index = (ulong)(long)st.GetNum(4);
        var len = str.Length;
        if (index > (ulong)len) index = (ulong)len;
        var i = (int)index;
        var output = new byte[len + 1];
        str.AsSpan(0, i).CopyTo(output);
        output[i] = c.Length > 0 ? c[0] : (byte)0; // c[0] of "" is the terminator
        str.AsSpan(i).CopyTo(output.AsSpan(i + 1));
        // a terminator inserted cuts the C string there
        var nul = Array.IndexOf(output, (byte)0);
        st.PushStr(nul >= 0 ? output[..nul] : output);
        return true;
    }
}
