// Ported from rathena src/map/script.cpp:17206-17219 (BUILDIN_FUNC(strtoupper)) (commit 1c33058), GPL-3.0.
// TOUPPER is the C locale one: only ASCII letters change.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>strtoupper(&lt;string&gt;)</summary>
public sealed class Strtoupper : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["strtoupper"];

    public bool Run(ScriptState st)
    {
        var output = (byte[])st.GetStr(2).Clone();
        for (var i = 0; i < output.Length; i++)
        {
            var c = output[i];
            output[i] = char.IsAsciiLetterLower((char)c) ? (byte)(c - 32) : c;
        }
        st.PushStr(output);
        return true;
    }
}
