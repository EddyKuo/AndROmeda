// Ported from rathena src/map/script.cpp:6335-6385 (BUILDIN_FUNC(cleararray)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>cleararray &lt;array variable&gt;,&lt;value&gt;,&lt;count&gt;;</summary>
public sealed class Cleararray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["cleararray"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:cleararray: not a variable");
            return false;
        }
        var id = data.RefId;
        var start = data.RefIndex;
        var name = st.RefName(data);
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_cleararray")) return true; // no player attached

        var end = unchecked(start + (uint)st.GetNum(4));
        if (end > Arrays.MaxSize) end = Arrays.MaxSize;

        if (ScriptVm.IsStringVariable(name))
        {
            var value = st.GetStr(3);
            for (; start < end; ++start) st.Vm.SetRegStr(st, 0, RegDb.Uid(id, start), name, value, st.GetRef(2));
        }
        else
        {
            var value = st.GetNum64(3);
            for (; start < end; ++start) st.Vm.SetRegNum(st, 0, RegDb.Uid(id, start), name, value, st.GetRef(2));
        }
        return true;
    }
}
