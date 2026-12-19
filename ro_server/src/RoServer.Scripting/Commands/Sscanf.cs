// Ported from rathena src/map/script.cpp:17555-17660 (BUILDIN_FUNC(sscanf)) (commit 1c33058), GPL-3.0.
// rathena calls the C library's sscanf once per target with the format so far, the earlier conversions turned into
// %*...; CScanf below is that sscanf for the conversions scripts use (d i u o x X s c [ n, widths, h/l/ll/j/z/t/L).
// Left out: floating point conversions (%f %e %g %a) and %p, which no script target can hold.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>sscanf("&lt;string&gt;","&lt;format&gt;"{,&lt;variable&gt;...}): the number of variables set, -1 on an error.</summary>
public sealed class Sscanf : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sscanf"];

    public bool Run(ScriptState st)
    {
        var str = st.GetStr(2);
        var format = st.GetStr(3);
        var argc = st.LastData - 3;
        if (format.Length != 0 && str.Length == 0)
        {
            // If the source string is empty but the format string is not, we return -1 according to the C specs.
            st.PushInt(-1);
            return true;
        }
        var buf = new List<byte>(format.Length * 2);
        var arg = 0;
        var q = 0;
        int p;
        while ((p = Array.IndexOf(format, (byte)'%', q)) >= 0)
        {
            if (p != q)
            {
                buf.AddRange(format[q..p]);
                q = p;
            }
            p = q + 1;
            if (p < format.Length && format[p] is (byte)'*' or (byte)'%')
            {
                // Skip
                buf.AddRange(format[q..Math.Min(q + 2, format.Length)]);
                q += 2;
                continue;
            }
            if (arg >= argc)
            {
                st.Vm.Host.Log("buildin_sscanf: Not enough arguments passed!");
                st.PushInt(-1);
                return false;
            }
            p = Array.IndexOf(format, (byte)'%', q + 1);
            if (p < 0) p = format.Length; // EOS
            var specAt = buf.Count;
            buf.AddRange(format[q..p]);
            q = p;

            // Validate output
            var data = st.GetData(arg + 4);
            if (!data.IsReference || st.Vm.Env.Str[data.RefId].Type is not (COp.C_NAME or COp.C_NOP))
            {
                st.Vm.Host.Log("buildin_sscanf: Target argument is not a variable!");
                st.PushInt(-1);
                return false;
            }
            var name = st.RefName(data);
            if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_sscanf"))
            {
                st.PushInt(-1);
                return false;
            }
            // Save value if any
            var isString = ScriptVm.IsStringVariable(name);
            if (!CScanf.ScanOne([.. buf], str, out var num, out var text) || (text is null) == isString)
            {
                st.Vm.Host.Log($"buildin_sscanf: sscanf failed to scan value for {(isString ? "string" : "integer")} variable \"{CType.Latin1(name)}\".");
                st.PushInt(-1);
                return false;
            }
            if (isString) st.Vm.SetRegStr(st, 0, data.Num, name, text!, data.Ref);
            else st.Vm.SetRegNum(st, 0, data.Num, name, (int)num, data.Ref);
            arg++;

            // Disable used format (%... -> %*...)
            buf.Insert(specAt + 1, (byte)'*');
        }
        st.PushInt(arg);
        return true;
    }
}

/// <summary>The C library's sscanf for one assigned conversion (the others suppressed with *).</summary>
public static class CScanf
{
    /// <summary>
    /// Runs format over input; true when exactly the one unsuppressed conversion was assigned. An integer conversion
    /// gives num (text null), %s %c %[ give text.
    /// </summary>
    public static bool ScanOne(byte[] format, byte[] input, out long num, out byte[]? text)
    {
        num = 0;
        text = null;
        var assigned = 0;
        int i = 0, f = 0;
        while (f < format.Length)
        {
            var c = format[f];
            if (CType.IsSpace(c))
            {
                while (f < format.Length && CType.IsSpace(format[f])) f++;
                while (i < input.Length && CType.IsSpace(input[i])) i++;
                continue;
            }
            if (c != '%' || (f + 1 < format.Length && format[f + 1] == '%'))
            {
                if (c == '%')
                {
                    f++;
                    while (i < input.Length && CType.IsSpace(input[i])) i++;
                }
                if (i >= input.Length || input[i] != format[f]) break;
                i++;
                f++;
                continue;
            }
            f++;
            var suppress = f < format.Length && format[f] == '*';
            if (suppress) f++;
            var width = 0;
            while (f < format.Length && format[f] is >= (byte)'0' and <= (byte)'9') width = width * 10 + (format[f++] - '0');
            while (f < format.Length && format[f] is (byte)'h' or (byte)'l' or (byte)'j' or (byte)'z' or (byte)'t' or (byte)'L' or (byte)'q') f++;
            if (f >= format.Length) break;
            var conv = format[f++];
            if (conv == 'n')
            {
                if (!suppress) { num = i; text = null; }
                continue;
            }
            if (conv is not ((byte)'c' or (byte)'['))
                while (i < input.Length && CType.IsSpace(input[i])) i++;
            if (i >= input.Length) break; // input failure
            var max = width > 0 ? width : int.MaxValue;
            switch (conv)
            {
                case (byte)'d' or (byte)'i' or (byte)'u' or (byte)'o' or (byte)'x' or (byte)'X':
                    {
                        var radix = conv switch { (byte)'o' => 8, (byte)'x' or (byte)'X' => 16, (byte)'i' => 0, _ => 10 };
                        if (!Integer(input, ref i, max, radix, out var v)) return false;
                        if (!suppress) { num = v; text = null; assigned++; }
                        break;
                    }
                case (byte)'s':
                    {
                        var start = i;
                        while (i < input.Length && i - start < max && !CType.IsSpace(input[i])) i++;
                        if (!suppress) { text = input[start..i]; assigned++; }
                        break;
                    }
                case (byte)'c':
                    {
                        var n = width > 0 ? width : 1;
                        if (input.Length - i < n) return false;
                        if (!suppress) { text = input[i..(i + n)]; assigned++; }
                        i += n;
                        break;
                    }
                case (byte)'[':
                    {
                        var negate = f < format.Length && format[f] == '^';
                        if (negate) f++;
                        var set = new bool[256];
                        var first = true;
                        while (f < format.Length && (first || format[f] != ']'))
                        {
                            first = false;
                            if (f + 2 < format.Length && format[f + 1] == '-' && format[f + 2] != ']')
                            {
                                for (var b = format[f]; b <= format[f + 2] && b != 0; b++) { set[b] = true; if (b == 255) break; }
                                f += 3;
                            }
                            else set[format[f++]] = true;
                        }
                        if (f < format.Length) f++; // ']'
                        var start = i;
                        while (i < input.Length && i - start < max && set[input[i]] != negate) i++;
                        if (i == start) return false; // matching failure
                        if (!suppress) { text = input[start..i]; assigned++; }
                        break;
                    }
                default:
                    return false;
            }
        }
        return assigned == 1;
    }

    // strtol-style digits for one conversion, at most max bytes (sign and prefix included)
    private static bool Integer(byte[] s, ref int i, int max, int radix, out long value)
    {
        value = 0;
        var start = i;
        var end = max == int.MaxValue ? s.Length : Math.Min(s.Length, i + max);
        var neg = false;
        if (i < end && s[i] is (byte)'+' or (byte)'-') neg = s[i++] == '-';
        if ((radix is 16 or 0) && i + 1 < end && s[i] == '0' && (s[i + 1] | 0x20) == 'x' && i + 2 < end && IsDigit(s[i + 2], 16))
        {
            i += 2;
            radix = 16;
        }
        else if (radix == 0) radix = i < end && s[i] == '0' ? 8 : 10;
        var digits = i;
        ulong v = 0;
        while (i < end && IsDigit(s[i], radix)) v = unchecked(v * (ulong)radix + (ulong)Digit(s[i++]));
        if (i == digits)
        {
            i = start;
            return false;
        }
        value = neg ? unchecked(-(long)v) : unchecked((long)v);
        return true;
    }

    private static int Digit(byte c) => c switch
    {
        >= (byte)'0' and <= (byte)'9' => c - '0',
        >= (byte)'a' and <= (byte)'z' => c - 'a' + 10,
        >= (byte)'A' and <= (byte)'Z' => c - 'A' + 10,
        _ => 99,
    };

    private static bool IsDigit(byte c, int radix) => Digit(c) < radix;
}
