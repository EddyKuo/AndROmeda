// Ported from rathena src/map/script.cpp:5465-5512 (BUILDIN_FUNC(callsub)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>callsub &lt;label&gt;{,&lt;arg&gt;...};</summary>
public sealed class Callsub : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["callsub"];

    public bool Run(ScriptState st)
    {
        var pos = st.GetNum(2);
        if (!st.GetData(2).IsLabel && !st.GetData(2).IsFuncLabel)
        {
            st.Vm.Fail(st, "buildin_callsub: Argument is not a label");
            return false;
        }

        var stack = st.Stack;
        var scope = stack.Scope;
        int i, j;
        for (i = st.Start + 3, j = 0; i < st.End; i++, j++)
        {
            ref var data = ref stack.PushCopy(i);
            if (data.IsReference && data.Ref is null)
            {
                var name = st.RefName(data);
                if (name[0] == '.' && name.Length > 1 && name[1] == '@') data.Ref = scope;
            }
        }

        var ri = new RetInfo
        {
            Script = st.Script,
            Scope = scope,
            Pos = st.Pos,
            NArgs = j,
            DefSp = stack.DefSp,
        };
        stack.PushRetInfo(ri, null);

        st.Pos = pos;
        stack.DefSp = stack.Sp;
        st.State = ScriptRunState.Goto;
        stack.Scope = new RegDb();
        return true;
    }
}
