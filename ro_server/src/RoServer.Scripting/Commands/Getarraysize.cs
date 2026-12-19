// Ported from rathena src/map/script.cpp:6482-6510 (BUILDIN_FUNC(getarraysize)) and 2949-2975 (script_array_highest_key) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getarraysize(&lt;array variable&gt;)</summary>
public sealed class Getarraysize : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getarraysize"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:getarraysize: not a variable");
            st.PushNil();
            return false;
        }
        var name = st.RefName(data);
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_getarraysize")) return true; // no player attached

        var db = st.Vm.StoreOf(st, name, data.Ref);
        st.PushInt(db?.HighestKey(data.RefId, ScriptVm.IsStringVariable(name)) ?? 0); // add_word(name) is the reference id
        return true;
    }
}
