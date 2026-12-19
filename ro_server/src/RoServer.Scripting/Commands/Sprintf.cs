// Ported from rathena src/map/script.cpp:17415-17549 (BUILDIN_FUNC(sprintf)) (commit 1c33058), GPL-3.0.
// rathena hands each "%conversion + text up to the next %" piece to the C library's printf (StringBuf_Printf) with
// one argument; CPrintf below is that printf for one conversion: flags -+ #0, width, precision, the h/l/ll/j/z/t/L
// length modifiers and d i u o x X c s, plus e E f F g G a A for a number. A '*' width or precision would read an
// argument the script did not give (undefined in C); it is taken as 0 here.
// Left out (undefined behaviour in C, "the scripter's responsibility"): an argument whose type does not fit the
// conversion. Here a string given to a number conversion is printed as atoi of it, and a number given to %s or %c
// is printed as its decimal text / its low byte.
using System.Globalization;
using System.Text;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>sprintf(&lt;format&gt;{,&lt;param&gt;...}): C sprintf without %n; the text is returned.</summary>
public sealed class Sprintf : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["sprintf"];

    public bool Run(ScriptState st)
    {
        // Fetch init data
        var format = st.GetStr(2);
        var argc = st.LastData - 2;
        // Skip parsing, where no parsing is required.
        if (format.Length == 0)
        {
            st.PushConstStr([]);
            return true;
        }
        // Need not be parsed, just solve stuff like %%.
        if (argc <= 0)
        {
            st.PushStr(format);
            return true;
        }

        var final = new List<byte>(format.Length * 2);
        var arg = 0;
        var q = 0;
        int p;
        while ((p = Array.IndexOf(format, (byte)'%', q)) >= 0)
        {
            if (p != q)
            {
                final.AddRange(format.AsSpan(q, p - q));
                q = p;
            }
            p = q + 1;
            if (p < format.Length && format[p] == '%')
            {
                // %%
                final.Add((byte)'%');
                q += 2;
                continue;
            }
            if (p < format.Length && format[p] == 'n')
            {
                // %n
                st.Vm.Host.Log("buildin_sprintf: Format %n not supported! Skipping...");
                q += 2;
                continue;
            }
            if (arg >= argc)
            {
                st.Vm.Host.Log("buildin_sprintf: Not enough arguments passed!");
                st.PushConstStr([]);
                return false;
            }
            p = q + 1 < format.Length ? Array.IndexOf(format, (byte)'%', q + 1) : -1;
            if (p < 0) p = format.Length; // EOS
            var piece = format[q..p];
            q = p;

            // Note: This assumes the passed value being the correct type to the current format specifier.
            var data = st.GetData(arg + 3);
            object value;
            if (data.IsString) value = st.GetStr(arg + 3); // String
            else if (data.IsInt) value = (long)st.GetNum(arg + 3); // Number
            else if (data.IsReference)
            {
                // Variable
                var name = st.RefName(data);
                value = name.Length > 0 && name[^1] == '$' ? st.GetStr(arg + 3) : (long)st.GetNum(arg + 3);
            }
            else
            {
                // Unsupported type
                st.Vm.Host.Log("buildin_sprintf: Unknown argument type!");
                st.PushConstStr([]);
                return false;
            }
            final.AddRange(CPrintf(piece, value));
            arg++;
        }
        // Append anything left
        if (q < format.Length) final.AddRange(format.AsSpan(q));
        // Passed more, than needed
        if (arg < argc) st.Vm.Host.Log("buildin_sprintf: Unused arguments passed.");
        st.PushStr([.. final]);
        return true;
    }

    /// <summary>printf of a piece "%[flags][width][.precision][length]conv" plus the text after it, with one argument.</summary>
    internal static byte[] CPrintf(byte[] piece, object value)
    {
        var i = 1;
        bool left = false, plus = false, space = false, alt = false, zero = false;
        for (; i < piece.Length; i++)
        {
            switch (piece[i])
            {
                case (byte)'-': left = true; continue;
                case (byte)'+': plus = true; continue;
                case (byte)' ': space = true; continue;
                case (byte)'#': alt = true; continue;
                case (byte)'0': zero = true; continue;
            }
            break;
        }
        var width = 0;
        if (i < piece.Length && piece[i] == '*') i++;
        else while (i < piece.Length && piece[i] is >= (byte)'0' and <= (byte)'9') width = width * 10 + (piece[i++] - '0');
        int? precision = null;
        if (i < piece.Length && piece[i] == '.')
        {
            i++;
            var pr = 0;
            if (i < piece.Length && piece[i] == '*') i++;
            else while (i < piece.Length && piece[i] is >= (byte)'0' and <= (byte)'9') pr = pr * 10 + (piece[i++] - '0');
            precision = pr;
        }
        var lengthMod = "";
        while (i < piece.Length && piece[i] is (byte)'h' or (byte)'l' or (byte)'j' or (byte)'z' or (byte)'t' or (byte)'L' or (byte)'q')
            lengthMod += (char)piece[i++];
        if (i >= piece.Length) return piece; // no conversion: printed as written
        var conv = (char)piece[i];
        var rest = piece.AsSpan(i + 1);

        long num = value switch { long l => l, byte[] s => Atoi(s), _ => 0 };
        byte[] body;
        var prefix = "";
        var numeric = true;
        switch (conv)
        {
            case 'd' or 'i':
            {
                var v = Signed(num, lengthMod);
                var digits = Digits((ulong)Math.Abs((decimal)v), 10, false, precision);
                prefix = v < 0 ? "-" : plus ? "+" : space ? " " : "";
                body = Encoding.Latin1.GetBytes(digits);
                break;
            }
            case 'u' or 'o' or 'x' or 'X':
            {
                var v = Unsigned(num, lengthMod);
                var radix = conv switch { 'o' => 8, 'u' => 10, _ => 16 };
                var digits = Digits(v, radix, conv == 'X', precision);
                if (alt && conv == 'o' && !digits.StartsWith('0')) digits = "0" + digits;
                if (alt && conv is 'x' or 'X' && v != 0) prefix = conv == 'x' ? "0x" : "0X";
                body = Encoding.Latin1.GetBytes(digits);
                break;
            }
            case 'c':
                numeric = false;
                body = [value is byte[] cs ? (cs.Length > 0 ? cs[0] : (byte)0) : (byte)num];
                break;
            case 's':
            {
                numeric = false;
                var s = value is byte[] bs ? bs : Encoding.Latin1.GetBytes(num.ToString(CultureInfo.InvariantCulture));
                if (precision is { } pr && s.Length > pr) s = s[..pr];
                body = s;
                break;
            }
            case 'e' or 'E' or 'f' or 'F' or 'g' or 'G' or 'a' or 'A':
            {
                double d = num;
                var text = Floating(Math.Abs(d), conv, precision ?? 6, alt);
                prefix = d < 0 ? "-" : plus ? "+" : space ? " " : "";
                body = Encoding.Latin1.GetBytes(text);
                break;
            }
            default:
                return piece; // unknown conversion: printed as written
        }
        var padLen = width - prefix.Length - body.Length;
        var outp = new List<byte>(Math.Max(width, body.Length) + rest.Length);
        // the 0 flag pads numbers after the sign; it is ignored with - and, for integers, with a precision
        var zeroPad = zero && !left && numeric && !(precision is not null && conv is not ('e' or 'E' or 'f' or 'F' or 'g' or 'G' or 'a' or 'A'));
        if (padLen > 0 && !left && !zeroPad) outp.AddRange(Enumerable.Repeat((byte)' ', padLen));
        outp.AddRange(Encoding.Latin1.GetBytes(prefix));
        if (padLen > 0 && zeroPad) outp.AddRange(Enumerable.Repeat((byte)'0', padLen));
        outp.AddRange(body);
        if (padLen > 0 && left) outp.AddRange(Enumerable.Repeat((byte)' ', padLen));
        outp.AddRange(rest);
        return [.. outp];
    }

    private static long Signed(long v, string len) => len switch
    {
        "hh" => (sbyte)v,
        "h" => (short)v,
        "l" or "ll" or "j" or "z" or "t" or "q" or "L" => v,
        _ => (int)v,
    };

    private static ulong Unsigned(long v, string len) => len switch
    {
        "hh" => (byte)v,
        "h" => (ushort)v,
        "l" or "ll" or "j" or "z" or "t" or "q" or "L" => (ulong)v,
        _ => (uint)v,
    };

    private static string Digits(ulong v, int radix, bool upper, int? precision)
    {
        var s = radix switch
        {
            10 => v.ToString(CultureInfo.InvariantCulture),
            16 => v.ToString(upper ? "X" : "x", CultureInfo.InvariantCulture),
            _ => Convert.ToString((long)v, 8),
        };
        if (precision is { } p)
        {
            if (p == 0 && v == 0) return ""; // a zero precision prints no digits for 0
            if (s.Length < p) s = s.PadLeft(p, '0');
        }
        return s;
    }

    private static string Floating(double d, char conv, int precision, bool alt)
    {
        var ci = CultureInfo.InvariantCulture;
        switch (conv)
        {
            case 'f' or 'F':
            {
                var s = d.ToString("F" + precision, ci);
                return alt && precision == 0 ? s + "." : s;
            }
            case 'e' or 'E':
            {
                var s = d.ToString((conv == 'e' ? "e" : "E") + precision, ci); // e.g. 1.500000e+003
                var at = s.IndexOfAny(['e', 'E']);
                var exp = int.Parse(s[(at + 1)..], ci);
                var mant = alt && precision == 0 ? s[..at] + "." : s[..at]; // '#': the point even without digits
                return mant + s[at] + (exp < 0 ? "-" : "+") + Math.Abs(exp).ToString("00", ci);
            }
            case 'g' or 'G':
            {
                var p = precision == 0 ? 1 : precision;
                var exp = d == 0 ? 0 : (int)Math.Floor(Math.Log10(d));
                string s;
                if (exp < -4 || exp >= p) s = Floating(d, conv == 'g' ? 'e' : 'E', p - 1, alt);
                else
                {
                    s = d.ToString("F" + Math.Max(0, p - 1 - exp), ci);
                    if (alt && !s.Contains('.')) s += "."; // '#': the point even without digits
                }
                if (!alt && s.Contains('.'))
                {
                    var e = s.IndexOfAny(['e', 'E']);
                    var mant = e >= 0 ? s[..e] : s;
                    var tail = e >= 0 ? s[e..] : "";
                    mant = mant.TrimEnd('0').TrimEnd('.');
                    s = mant + tail;
                }
                return s;
            }
            default: // a / A: integers only reach here, so the value is exact
            {
                if (d == 0) return conv == 'a' ? "0x0p+0" : "0X0P+0";
                var exp = (int)Math.Floor(Math.Log2(d));
                var mant = d / Math.Pow(2, exp);
                var frac = (ulong)((mant - 1) * (1UL << 52));
                var hex = frac.ToString("x13", ci).TrimEnd('0');
                var s = "0x1" + (hex.Length > 0 ? "." + hex : "") + "p" + (exp < 0 ? "-" : "+") + Math.Abs(exp).ToString(ci);
                return conv == 'A' ? s.ToUpperInvariant() : s;
            }
        }
    }

    /// <summary>atoi of a script string.</summary>
    private static long Atoi(byte[] s)
    {
        var i = 0;
        while (i < s.Length && s[i] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\f' or (byte)'\v') i++;
        var neg = false;
        if (i < s.Length && s[i] is (byte)'+' or (byte)'-') neg = s[i++] == '-';
        long v = 0;
        while (i < s.Length && s[i] is >= (byte)'0' and <= (byte)'9') v = unchecked(v * 10 + (s[i++] - '0'));
        return neg ? -v : v;
    }
}
