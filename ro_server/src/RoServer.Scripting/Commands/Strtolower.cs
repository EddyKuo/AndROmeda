// Ported from rathena src/map/script.cpp:17224-17237 (BUILDIN_FUNC(strtolower)) (commit 1c33058), GPL-3.0.
// TOLOWER is the C locale one: only ASCII letters change.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>strtolower(&lt;string&gt;)</summary>
public sealed class Strtolower : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["strtolower"];

    public bool Run(ScriptState st)
    {
        var output = (byte[])st.GetStr(2).Clone();
        for (var i = 0; i < output.Length; i++)
        {
            var c = output[i];
            output[i] = char.IsAsciiLetterUpper((char)c) ? (byte)(c + 32) : c;
        }
        st.PushStr(output);
        return true;
    }
}
