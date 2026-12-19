// The parts of C's sscanf and atoi that rathena's atcommand.cpp uses to read
// arguments, so "@monster \"My Poring\" 1002 3" splits the same way here.
// Supported conversions: %Nd, %Ns, %N[^c] (a set that excludes one character),
// whitespace in the format (skips any whitespace) and literal characters.
// Not supported: other scanset forms and %lx; a field longer than N stops at N
// like C does, and the rest stays for the next conversion.
using System.Globalization;

namespace RoServer.Modules.Gm;

public static class Scan
{
    /// <summary>sscanf: returns the number of conversions assigned (-1 on empty input, like EOF); values in order.</summary>
    public static int Sscanf(string? input, string format, out List<string> values)
    {
        values = [];
        input ??= "";
        int i = 0, f = 0;
        if (input.Length == 0) return -1;
        while (f < format.Length)
        {
            var fc = format[f];
            if (char.IsWhiteSpace(fc))
            {
                while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
                f++;
                continue;
            }
            if (fc != '%')
            {
                if (i >= input.Length || input[i] != fc) return values.Count;
                i++; f++;
                continue;
            }
            f++;
            var width = 0;
            while (f < format.Length && char.IsDigit(format[f])) width = width * 10 + (format[f++] - '0');
            if (width == 0) width = int.MaxValue;
            var conv = format[f++];
            if (conv == '[')
            {
                // only "[^c]" is used
                if (format[f] != '^') throw new FormatException("only %[^c] is supported");
                var stop = format[f + 1];
                f += 3; // "^c]"
                var start = i;
                while (i < input.Length && input[i] != stop && i - start < width) i++;
                if (i == start) return values.Count;
                values.Add(input[start..i]);
                continue;
            }
            while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
            if (i >= input.Length) return values.Count == 0 ? -1 : values.Count;
            switch (conv)
            {
                case 's':
                {
                    var start = i;
                    while (i < input.Length && !char.IsWhiteSpace(input[i]) && i - start < width) i++;
                    values.Add(input[start..i]);
                    break;
                }
                case 'd':
                {
                    var start = i;
                    if (i < input.Length && (input[i] == '-' || input[i] == '+') && i - start < width) i++;
                    var digits = i;
                    while (i < input.Length && char.IsDigit(input[i]) && i - start < width) i++;
                    if (i == digits) return values.Count;
                    values.Add(Clamp(input[start..i]).ToString(CultureInfo.InvariantCulture));
                    break;
                }
                default:
                    throw new FormatException($"%{conv} is not supported");
            }
        }
        return values.Count;
    }

    /// <summary>atoi: leading whitespace, an optional sign and digits; 0 when there are none.</summary>
    public static int Atoi(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        var start = i;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        var digits = i;
        while (i < s.Length && char.IsDigit(s[i])) i++;
        return i == digits ? 0 : Clamp(s[start..i]);
    }

    private static int Clamp(string number) =>
        decimal.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v)
            ? (int)Math.Clamp(v, int.MinValue, int.MaxValue)
            : number.StartsWith('-') ? int.MinValue : int.MaxValue;

    public static int Int(List<string> values, int index, int fallback = 0) =>
        index < values.Count ? int.Parse(values[index], CultureInfo.InvariantCulture) : fallback;
}
