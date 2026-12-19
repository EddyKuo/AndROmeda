// Ported from rathena src/map/script.cpp:17077-17113 (BUILDIN_FUNC(charisalpha), charisupper, charislower),
// 17684-17717 (BUILDIN_FUNC(strpos)) and 27891-27926 (BUILDIN_FUNC(preg_match)) (commit 1c33058), GPL-3.0.
// preg_match uses .NET regular expressions in place of PCRE (the patterns the NPC scripts use are in both); a
// pattern that does not compile, or runs longer than 100 ms, gives 0.
using System.Text.RegularExpressions;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>charisalpha / charisupper / charislower(&lt;str&gt;,&lt;index&gt;)</summary>
public sealed class Charisalpha : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["charisalpha", "charisupper", "charislower"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var pos = st.GetNum(3);
        var name = st.FuncName;
        var val = 0;
        if (pos >= 0 && pos < str.Length)
        {
            var c = str[(int)pos];
            val = name switch
            {
                "charisupper" => c is >= (byte)'A' and <= (byte)'Z' ? 1 : 0,
                "charislower" => c is >= (byte)'a' and <= (byte)'z' ? 1 : 0,
                _ => CType.IsAlpha(c) ? 1 : 0,
            };
        }
        st.PushInt(val);
        return true;
    }
}

/// <summary>strpos(&lt;haystack&gt;,&lt;needle&gt;{,&lt;offset&gt;}): the first index of needle from offset, or -1.</summary>
public sealed class Strpos : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["strpos"];

    public bool Run(ScriptState st)
    {
        var haystack = st.GetStr(2);
        var needle = st.GetStr(3);
        var i = st.GetOptNum(4);
        if (needle.Length == 0 || needle[0] == 0)
        {
            st.PushInt(-1);
            return true;
        }
        var n = Array.IndexOf(needle, (byte)0) is >= 0 and var z ? needle.AsSpan(0, z) : needle;
        var h = Array.IndexOf(haystack, (byte)0) is >= 0 and var zh ? haystack.AsSpan(0, zh) : haystack;
        for (; i < h.Length; i++)
        {
            if (i < 0) continue; // a negative offset reads before the string in C; nothing matches there
            if (h[(int)i..].StartsWith(n))
            {
                st.PushInt(i);
                return true;
            }
        }
        st.PushInt(-1);
        return true;
    }
}

/// <summary>preg_match(&lt;pattern&gt;,&lt;string&gt;{,&lt;offset&gt;}): 0 for no match, else pcre_exec's count.</summary>
public sealed class PregMatch : IScriptCommand
{
    private const int OvectorGroups = 30 / 3;

    public IReadOnlyList<string> Names { get; } = ["preg_match"];

    public bool Run(ScriptState st)
    {
        var pattern = st.GetLatin1(2);
        var subject = st.GetLatin1(3);
        var offset = st.GetOptNum(4);
        st.PushInt(Match(pattern, subject, offset));
        return true;
    }

    /// <summary>pcre_exec's value: 1 + the highest group that matched (0 when there are more than 10).</summary>
    internal static int Match(string pattern, string subject, long offset)
    {
        if (offset < 0 || offset > subject.Length) return 0; // PCRE_ERROR_BADOFFSET
        try
        {
            var m = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).Match(subject, (int)offset);
            if (!m.Success) return 0;
            var r = 1;
            for (var g = m.Groups.Count - 1; g > 0; g--)
                if (m.Groups[g].Success) { r = g + 1; break; }
            return r > OvectorGroups ? OvectorGroups : r; // r == 0 (ovector too small) pushes 30 / 3
        }
        catch (ArgumentException) { return 0; }
        catch (RegexMatchTimeoutException) { return 0; }
    }
}
