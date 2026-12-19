// Ported from rathena src/map/script.cpp:17944-17963 (BUILDIN_FUNC(compare), strcmp) and
// src/common/strlib.cpp stristr (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>compare("&lt;string&gt;","&lt;substring&gt;"): case-insensitive substring search; strcmp("&lt;a&gt;","&lt;b&gt;").</summary>
public sealed class Compare : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["compare", "strcmp"];

    public bool Run(ScriptState st)
    {
        var a = st.GetStr(2);
        var b = st.GetStr(3);
        if (st.FuncName == "strcmp")
        {
            var c = a.AsSpan().SequenceCompareTo(b); // strcmp: unsigned bytes
            st.PushInt(Math.Sign(c));
            return true;
        }
        st.PushInt(StriStr(a, b) >= 0 ? 1 : 0);
        return true;
    }

    /// <summary>stristr: the first position of needle in haystack ignoring ASCII case, -1 when absent ("" is found at 0).</summary>
    public static int StriStr(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        if (needle.Length == 0) return 0;
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && CType.ToUpper(haystack[i + j]) == CType.ToUpper(needle[j])) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }
}
