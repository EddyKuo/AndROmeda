// Ported from rathena src/map/script.cpp:18016-18039 (BUILDIN_FUNC(setd)) and 18155-18170 (getd)
// (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>setd "&lt;variable name&gt;",&lt;value&gt;{,&lt;char id&gt;}; getd("&lt;variable name&gt;"): a variable named at run time.</summary>
public sealed class Setd : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setd", "getd"];

    public bool Run(ScriptState st)
    {
        var (name, elem) = Parse(st.GetStr(2));
        if (st.FuncName == "getd")
        {
            // Push the 'pointer' so it's more flexible [Lance]
            st.Stack.Push(COp.C_NAME, RegDb.Uid(st.Vm.Env.Str.Add(name), (uint)elem));
            return true;
        }
        var rid = 0;
        if (name.Length == 0 || Arrays.NeedsPlayer(name))
            if (!st.Vm.CharId2Sd(st, 4, "buildin_setd", out rid)) return false;
        var uid = RegDb.Uid(st.Vm.Env.Str.Add(name), (uint)elem);
        if (ScriptVm.IsStringVariable(name)) st.Vm.SetRegStr(st, rid, uid, name, st.GetStr(3), null);
        else st.Vm.SetRegNum(st, rid, uid, name, st.GetNum64(3), null);
        return true;
    }

    /// <summary>sscanf(buffer, "%99[^[][%11d]", varname, &amp;elem): the name up to '[', then the index (0 without one).</summary>
    public static (byte[] Name, int Elem) Parse(byte[] buffer)
    {
        var end = Array.IndexOf(buffer, (byte)'[');
        if (end < 0) end = buffer.Length;
        var name = buffer[..Math.Min(end, 99)];
        var elem = 0;
        if (end < buffer.Length && end <= 99)
        {
            var digits = buffer.AsSpan(end + 1);
            var n = 0;
            while (n < digits.Length && n < 11 && (char.IsAsciiDigit((char)digits[n]) || (n == 0 && digits[n] is (byte)'-' or (byte)'+'))) n++;
            if (n > 0 && int.TryParse(System.Text.Encoding.Latin1.GetString(digits[..n]), out var e)) elem = e;
        }
        return (name, elem);
    }
}
