// Ported from rathena src/map/script.cpp:17913-17941 (BUILDIN_FUNC(atoi), axtoi, strtol) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>atoi("&lt;string&gt;"), axtoi("&lt;hex&gt;"), strtol("&lt;string&gt;",&lt;base&gt;)</summary>
public sealed class Atoi : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["atoi", "axtoi", "strtol"];

    public bool Run(ScriptState st)
    {
        var s = st.GetStr(2);
        switch (st.FuncName)
        {
            case "atoi":
                st.PushInt((int)StrTol(s, 10)); // atoi: int, overflow wraps like the C library on 64-bit long
                break;
            case "axtoi":
                st.PushInt((int)Math.Clamp(StrTol(s, 16), int.MinValue, int.MaxValue)); // cap_value(value, INT_MIN, INT_MAX)
                break;
            default:
                st.PushInt((int)Math.Clamp(StrTol(s, st.GetNum(3)), int.MinValue, int.MaxValue));
                break;
        }
        return true;
    }

    /// <summary>strtol (64-bit long): leading spaces, a sign, "0x" for base 16 / 0, digits until the first other byte; saturates.</summary>
    public static long StrTol(ReadOnlySpan<byte> s, int radix)
    {
        var i = 0;
        while (i < s.Length && CType.IsSpace(s[i])) i++;
        var neg = false;
        if (i < s.Length && (s[i] == '+' || s[i] == '-')) neg = s[i++] == '-';
        if ((radix == 0 || radix == 16) && i + 1 < s.Length && s[i] == '0' && (s[i + 1] | 0x20) == 'x' && i + 2 < s.Length && Digit(s[i + 2]) < 16)
        {
            i += 2;
            radix = 16;
        }
        else if (radix == 0) radix = i < s.Length && s[i] == '0' ? 8 : 10;
        if (radix is < 2 or > 36) return 0; // EINVAL
        ulong v = 0;
        var over = false;
        for (; i < s.Length; i++)
        {
            var d = Digit(s[i]);
            if (d >= radix) break;
            if (!over)
            {
                var next = v * (ulong)radix + (ulong)d;
                if (next / (ulong)radix != v || next > (neg ? (ulong)long.MaxValue + 1 : long.MaxValue)) over = true;
                else v = next;
            }
        }
        if (over) return neg ? long.MinValue : long.MaxValue;
        return neg ? (long)(0 - v) : (long)v;
    }

    private static int Digit(byte c) => c switch
    {
        >= (byte)'0' and <= (byte)'9' => c - '0',
        >= (byte)'a' and <= (byte)'z' => c - 'a' + 10,
        >= (byte)'A' and <= (byte)'Z' => c - 'A' + 10,
        _ => 99,
    };
}
