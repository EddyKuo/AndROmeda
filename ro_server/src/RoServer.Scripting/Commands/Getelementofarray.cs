// Ported from rathena src/map/script.cpp:6638-6664 (BUILDIN_FUNC(getelementofarray)) (commit 1c33058), GPL-3.0.
// Emitted by the parser for name[index].
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getelementofarray(&lt;array variable&gt;,&lt;index&gt;)</summary>
public sealed class Getelementofarray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getelementofarray"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:getelementofarray: not a variable");
            st.PushNil();
            return true;
        }
        var id = data.RefId;
        long i = st.GetNum(3);
        if (i < 0 || i >= Arrays.MaxSize)
        {
            st.Vm.Fail(st, $"script:getelementofarray: index out of range ({i})");
            st.PushNil();
            return false;
        }
        st.Stack.Push(COp.C_NAME, RegDb.Uid(id, (uint)i), data.Ref);
        return true;
    }
}
