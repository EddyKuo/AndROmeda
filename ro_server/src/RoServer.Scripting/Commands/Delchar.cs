// Ported from rathena src/map/script.cpp:17180-17200 (BUILDIN_FUNC(delchar)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>delchar(&lt;string&gt;,&lt;index&gt;): the string without the character at index.</summary>
public sealed class Delchar : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["delchar"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var index = st.GetNum(3);
        var len = str.Length;
        if (index < 0 || index > len)
        {
            st.PushStr(str); // return original
            return true;
        }
        if (index == len)
        {
            // memcpy(&output[len], &str[len+1], 0) leaves output[len] unset in a len-byte buffer: the string as it was
            st.PushStr(str);
            return true;
        }
        var output = new byte[len - 1];
        str.AsSpan(0, index).CopyTo(output);
        str.AsSpan(index + 1).CopyTo(output.AsSpan(index));
        st.PushStr(output);
        return true;
    }
}
