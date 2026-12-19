// Ported from rathena src/map/script.cpp:6285-6328 (BUILDIN_FUNC(setarray)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>setarray &lt;array variable&gt;,&lt;value1&gt;{,&lt;value2&gt;...};</summary>
public sealed class Setarray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setarray"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:setarray: not a variable");
            return false;
        }
        var id = data.RefId;
        var start = data.RefIndex;
        var name = st.RefName(data);
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_setarray")) return true; // no player attached

        var end = start + (uint)(st.LastData - 2);
        if (end > Arrays.MaxSize) end = Arrays.MaxSize;

        var isString = ScriptVm.IsStringVariable(name);
        for (var i = 3; start < end; ++start, ++i)
        {
            if (isString) st.Vm.SetRegStr(st, 0, RegDb.Uid(id, start), name, st.GetStr(i), data.Ref);
            else st.Vm.SetRegNum(st, 0, RegDb.Uid(id, start), name, st.GetNum64(i), data.Ref);
        }
        return true;
    }
}
