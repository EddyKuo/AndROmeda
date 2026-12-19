// Ported from rathena src/map/script.cpp:2623-2655 (the DEBUG_DISASM block of
// parse_script_) and 3720-3762 (get_com, get_num) (commit 1c33058), GPL-3.0.
//
// Output format, one line per op: "%06x %s" (the position after the op byte and
// script_op2name), then " %d" for C_INT, " 0x%06x" for C_POS, " %s" (the name from
// the string table, or "?? unknown ??") for C_NAME, " %s" (raw bytes) for C_STR.
// Differences on purpose:
// - rAthena ends each line with CL_CLL ("\x1b[K", clear to end of line); it is
//   left out unless IncludeClearLine is set, the V2 comparison strips it.
// - " %d" is given an int64 in rAthena; on the x86-64 reference build printf reads
//   the low 32 bits, so the value is printed as (int32).
using System.Globalization;
using System.Text;

namespace RoServer.Scripting.Rathena;

public static class Disassembler
{
    /// <summary>get_com: the op at <paramref name="pos"/>; C_INT is not consumed.</summary>
    public static COp GetCom(byte[] script, ref int pos)
    {
        int i = 0, j = 0;
        if (script[pos] >= 0x80) return COp.C_INT;
        while (script[pos] >= 0x40)
        {
            i = script[pos++] << j;
            j += 6;
        }
        return (COp)(i + (script[pos++] << j));
    }

    /// <summary>get_num: a variable-length integer.</summary>
    public static long GetNum(byte[] script, ref int pos)
    {
        int i;
        for (i = 0; script[pos + i] >= 0xc0; i++) { }
        var end = i;
        long value = 0;
        for (; i > 0; i--)
        {
            value |= script[pos + i] & 0x3fL;
            value <<= 6;
        }
        value |= script[pos + i] & 0x3fL;
        pos += end + 1;
        return value;
    }

    public static int GetValue(byte[] buf, int i) => buf[i] | (buf[i + 1] << 8) | (buf[i + 2] << 16);

    /// <summary>The disassembly as raw bytes (names and strings are not decoded).</summary>
    public static byte[] Disassemble(byte[] code, StringTable str, bool includeClearLine = false)
    {
        using var o = new MemoryStream();
        void W(string s) => o.Write(Encoding.ASCII.GetBytes(s));
        var i = 0;
        while (i < code.Length)
        {
            var op = GetCom(code, ref i);
            W(i.ToString("x6", CultureInfo.InvariantCulture) + " " + COpNames.Name((int)op));
            switch (op)
            {
                case COp.C_INT:
                    W(" " + unchecked((int)GetNum(code, ref i)).ToString(CultureInfo.InvariantCulture));
                    break;
                case COp.C_POS:
                    W(" 0x" + GetValue(code, i).ToString("x6", CultureInfo.InvariantCulture));
                    i += 3;
                    break;
                case COp.C_NAME:
                    {
                        var j = GetValue(code, i);
                        o.WriteByte((byte)' ');
                        if (j == 0xffffff) W("?? unknown ??");
                        else o.Write(str.GetStr(j));
                        i += 3;
                        break;
                    }
                case COp.C_STR:
                    {
                        var j = Array.IndexOf(code, (byte)0, i) - i;
                        o.WriteByte((byte)' ');
                        o.Write(code, i, j);
                        i += j + 1;
                        break;
                    }
            }
            if (includeClearLine) W("\x1b[K");
            o.WriteByte((byte)'\n');
        }
        return o.ToArray();
    }

    /// <summary>The disassembly as text (Latin-1, one char per byte).</summary>
    public static string DisassembleText(ScriptCode code, StringTable str) => CType.Latin1(Disassemble(code.Code, str));
}
