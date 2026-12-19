// Ported from rathena src/map/script.cpp:5386-5399 (BUILDIN_FUNC(goto)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>goto &lt;label&gt;;</summary>
public sealed class Goto : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["goto"];

    public bool Run(ScriptState st)
    {
        if (!st.GetData(2).IsLabel)
        {
            st.Vm.Fail(st, "buildin_goto: Not a label");
            return false;
        }
        st.Pos = st.GetNum(2);
        st.State = ScriptRunState.Goto;
        return true;
    }
}
