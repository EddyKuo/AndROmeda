// Ported from rathena src/map/script.cpp:5404-5460 (BUILDIN_FUNC(callfunc)) (commit 1c33058), GPL-3.0.
// The ref[2] pair of reg_db becomes the two RegDb objects themselves.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>callfunc "&lt;function&gt;"{,&lt;arg&gt;...};</summary>
public sealed class Callfunc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["callfunc"];

    public bool Run(ScriptState st)
    {
        var str = st.GetLatin1(2);
        if (!st.Vm.Env.UserFunctions.TryGetValue(str, out var scr))
        {
            st.Vm.Fail(st, $"buildin_callfunc: Function not found! [{str}]");
            return false;
        }

        var stack = st.Stack;
        var scope = stack.Scope;
        var local = st.Script.Local;
        int i, j;
        for (i = st.Start + 3, j = 0; i < st.End; i++, j++)
        {
            ref var data = ref stack.PushCopy(i);
            if (data.IsReference && data.Ref is null)
            {
                var name = st.RefName(data);
                if (name[0] == '.') data.Ref = name.Length > 1 && name[1] == '@' ? scope : local;
            }
        }

        var ri = new RetInfo
        {
            Script = st.Script, // script code
            Scope = scope, // scope variables
            Pos = st.Pos, // script location
            NArgs = j, // argument count
            DefSp = stack.DefSp, // default stack pointer
        };
        stack.PushRetInfo(ri, null);

        st.Pos = 0;
        st.Script = scr;
        stack.DefSp = stack.Sp;
        st.State = ScriptRunState.Goto;
        stack.Scope = new RegDb();
        return true;
    }
}
