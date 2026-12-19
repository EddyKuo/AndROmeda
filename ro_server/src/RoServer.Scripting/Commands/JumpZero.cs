// Ported from rathena src/map/script.cpp:16125-16141 (BUILDIN_FUNC(jump_zero)) (commit 1c33058), GPL-3.0.
// Emitted by the parser for if/for/while/do (never written by hand in npc/).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>jump_zero &lt;value&gt;,&lt;label&gt;;</summary>
public sealed class JumpZero : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["jump_zero"];

    public bool Run(ScriptState st)
    {
        var sel = st.GetNum64(2);
        if (ScriptCoverage.On && st.GetData(3).IsLabel) ScriptCoverage.Branch(st.Script, st.GetNum(3), sel == 0); // PRD §9.4 V4
        if (sel == 0)
        {
            if (!st.GetData(3).IsLabel)
            {
                st.Vm.Fail(st, "script: jump_zero: not label !");
                return false;
            }
            st.Pos = st.GetNum(3);
            st.State = ScriptRunState.Goto;
        }
        return true;
    }
}
