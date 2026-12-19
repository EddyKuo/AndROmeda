// Ported from rathena src/common/cbasetypes.hpp:316-328 (ISSPACE, ISALNUM, ... in
// the C locale) and src/common/strlib.cpp:747-870 (sv_unescape_c, skip_escaped_c)
// (commit 1c33058), GPL-3.0. Works on raw bytes: script text is never decoded (§5.9).
using System.Text;

namespace RoServer.Scripting.Rathena;

internal static class CType
{
    /// <summary>toupper in the C locale.</summary>
    public static byte ToUpper(byte c) => c is >= (byte)'a' and <= (byte)'z' ? (byte)(c - 32) : c;

    public static bool IsSpace(byte c) => c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';
    public static bool IsDigit(byte c) => c is >= (byte)'0' and <= (byte)'9';
    public static bool IsAlpha(byte c) => c is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z';
    public static bool IsAlnum(byte c) => IsAlpha(c) || IsDigit(c);
    public static bool IsXDigit(byte c) => IsDigit(c) || c is >= (byte)'a' and <= (byte)'f' or >= (byte)'A' and <= (byte)'F';
    public static byte ToLower(byte c) => c is >= (byte)'A' and <= (byte)'Z' ? (byte)(c + 32) : c;

    /// <summary>Key for case-insensitive lookups the way strcasecmp compares (ASCII letters only).</summary>
    public static string LowerKey(ReadOnlySpan<byte> s)
    {
        return string.Create(s.Length, s.ToArray(), static (dst, src) =>
        {
            for (var i = 0; i < src.Length; i++) dst[i] = (char)ToLower(src[i]);
        });
    }

    /// <summary>strncasecmp(a, b, b.Length) == 0 for an ASCII literal <paramref name="b"/>.</summary>
    public static bool StartsWithNoCase(ReadOnlySpan<byte> a, string b)
    {
        if (a.Length < b.Length) return false;
        for (var i = 0; i < b.Length; i++)
            if (ToLower(a[i]) != ToLower((byte)b[i])) return false;
        return true;
    }

    public static bool EqualsNoCase(ReadOnlySpan<byte> a, string b) => a.Length == b.Length && StartsWithNoCase(a, b);

    /// <summary>strcasecmp(a, b) sign for two byte strings.</summary>
    public static int CompareNoCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var n = Math.Min(a.Length, b.Length);
        for (var i = 0; i < n; i++)
        {
            var d = ToLower(a[i]) - ToLower(b[i]);
            if (d != 0) return d;
        }
        return a.Length - b.Length;
    }

    public static string Latin1(ReadOnlySpan<byte> s) => Encoding.Latin1.GetString(s);
    public static byte[] Bytes(string latin1) => Encoding.Latin1.GetBytes(latin1);

    private const string EscapeSupported = "abtnvfr?\"'\\";

    /// <summary>skip_escaped_c: position after the escape sequence that starts at <paramref name="p"/>.</summary>
    public static int SkipEscapedC(byte[] b, int p)
    {
        if (At(b, p) != '\\') return p;
        ++p;
        switch (At(b, p))
        {
            case (byte)'x':
                ++p;
                while (IsXDigit(At(b, p))) ++p;
                break;
            case (byte)'0' or (byte)'1' or (byte)'2' or (byte)'3':
                ++p;
                if (At(b, p) is >= (byte)'0' and <= (byte)'7') ++p;
                if (At(b, p) is >= (byte)'0' and <= (byte)'7') ++p;
                break;
            default:
                if (At(b, p) != 0 && EscapeSupported.Contains((char)At(b, p))) ++p;
                break;
        }
        return p;
    }

    /// <summary>sv_unescape_c over src[start, start+len): the decoded bytes.</summary>
    public static List<byte> UnescapeC(byte[] src, int start, int len)
    {
        var o = new List<byte>(len);
        int i = 0;
        byte S(int k) => src[start + k];
        while (i < len)
        {
            if (S(i) == '\\')
            {
                ++i;
                if (i >= len) { /* "empty escape sequence" warning */ }
                else if (S(i) == 'x')
                {
                    byte c = 0;
                    ++i;
                    if (i >= len || !IsXDigit(S(i))) continue;
                    do
                    {
                        c = (byte)((c << 4) | HexVal(S(i)));
                        ++i;
                    } while (i < len && IsXDigit(S(i)));
                    o.Add(c);
                }
                else if (S(i) is (byte)'0' or (byte)'1' or (byte)'2' or (byte)'3')
                {
                    var c = (byte)(S(i) - '0');
                    ++i;
                    if (i < len && S(i) is >= (byte)'0' and <= (byte)'7') { c = (byte)((c << 3) | (S(i) - '0')); ++i; }
                    if (i < len && S(i) is >= (byte)'0' and <= (byte)'7') { c = (byte)((c << 3) | (S(i) - '0')); ++i; }
                    o.Add(c);
                }
                else
                {
                    o.Add(S(i) switch
                    {
                        (byte)'a' => 7, (byte)'b' => 8, (byte)'t' => 9, (byte)'n' => 10,
                        (byte)'v' => 11, (byte)'f' => 12, (byte)'r' => 13, (byte)'?' => (byte)'?',
                        var other => other,
                    });
                    ++i;
                }
            }
            else o.Add(S(i++));
        }
        return o;
    }

    private static int HexVal(byte c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    /// <summary>Byte at <paramref name="i"/>, or 0 past the end (C strings end in '\0').</summary>
    public static byte At(byte[] b, int i) => (uint)i < (uint)b.Length ? b[i] : (byte)0;
}
