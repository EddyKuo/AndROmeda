// Ported from rathena src/map/script.cpp:6201-6276 (BUILDIN_FUNC(setr), registered as set and setr) (commit 1c33058), GPL-3.0.
// set <variable>,<value>{,<charid>};  setr is what the parser emits for a = b, a += b, ++a, a++.
// The #if 0 array copy block of rAthena is left out, as it is compiled out there.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>set/setr.</summary>
public sealed class Setr : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["set", "setr"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:set: not a variable");
            return false;
        }

        var num = data.Num;
        var name = st.RefName(data);
        var prefix = name[0];
        var isSetr = st.FuncName == "setr";
        var pos = isSetr ? 5 : 4;

        var rid = 0;
        if (prefix != '$' && prefix != '.' && prefix != '\'' && !st.Vm.CharId2Sd(st, pos, "buildin_set", out rid))
        {
            st.Vm.Host.Log($"buildin_set: No player attached for player variable '{CType.Latin1(name)}'");
            return false;
        }

        if (isSetr && st.HasData(4))
        {
            // Optional argument used by post-increment/post-decrement constructs to return the previous value
            if (ScriptVm.IsStringVariable(name)) st.PushStr(st.GetStr(4));
            else st.PushInt(st.GetNum64(4));
        }
        else st.PushCopy(2); // Return a copy of the variable reference

        if (ScriptVm.IsStringVariable(name))
            st.Vm.SetRegStr(st, rid, num, name, st.GetStr(3), st.GetRef(2));
        else
            st.Vm.SetRegNum(st, rid, num, name, st.GetNum64(3), st.GetRef(2));
        return true;
    }
}
