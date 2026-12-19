// Ported from rathena src/map/script.cpp:5551-5574 (BUILDIN_FUNC(return)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>return {&lt;value&gt;};</summary>
public sealed class Return : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["return"];

    public bool Run(ScriptState st)
    {
        if (st.HasData(2))
        {
            // return value
            st.PushCopy(2);
            var top = st.Stack.Sp - 1;
            var data = st.Stack.Data[top];
            if (data.IsReference)
            {
                var name = st.RefName(data);
                if (name[0] == '.' && name.Length > 1 && name[1] == '@')
                {
                    // scope variable
                    if (data.Ref is null || data.Ref == st.Stack.Scope)
                        st.Vm.GetVal(st, top); // current scope, convert to value
                    ref var d = ref st.Stack.Data[top];
                    if (d.Ref is not null && st.Stack.DefSp >= 1 && d.Ref == st.Stack.Data[st.Stack.DefSp - 1].Ri?.Scope)
                        d.Ref = null; // Reference to the parent scope, remove reference pointer
                }
            }
        }
        else st.PushNil(); // no return value
        st.State = ScriptRunState.RetFunc;
        return true;
    }
}
