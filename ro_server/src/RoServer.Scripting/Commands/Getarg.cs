// Ported from rathena src/map/script.cpp:5518-5545 (BUILDIN_FUNC(getarg)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getarg(&lt;index&gt;{,&lt;default_value&gt;})</summary>
public sealed class Getarg : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getarg"];

    public bool Run(ScriptState st)
    {
        var stack = st.Stack;
        if (stack.DefSp < 1 || stack.Data[stack.DefSp - 1].Type != COp.C_RETINFO)
        {
            st.Vm.Fail(st, "buildin_getarg: No callfunc or callsub!");
            return false;
        }
        var ri = stack.Data[stack.DefSp - 1].Ri!;
        var idx = st.GetNum(2);

        if (idx >= 0 && idx < ri.NArgs) stack.PushCopy(stack.DefSp - 1 - ri.NArgs + idx);
        else if (st.HasData(3)) st.PushCopy(3);
        else
        {
            st.Vm.Fail(st, $"buildin_getarg: Index (idx={idx}) out of range (nargs={ri.NArgs}) and no default value found");
            return false;
        }
        return true;
    }
}
