// Ported from rathena src/map/script.cpp:22899-22912 (BUILDIN_FUNC(getargcount)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getargcount()</summary>
public sealed class Getargcount : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getargcount"];

    public bool Run(ScriptState st)
    {
        var stack = st.Stack;
        if (stack.DefSp < 1 || stack.Data[stack.DefSp - 1].Type != COp.C_RETINFO)
        {
            st.Vm.Fail(st, "script:getargcount: used out of function or callsub label!");
            return false;
        }
        st.PushInt(stack.Data[stack.DefSp - 1].Ri!.NArgs);
        return true;
    }
}
