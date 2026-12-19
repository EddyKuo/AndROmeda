// Ported from rathena src/map/script.cpp:6673-6739 (BUILDIN_FUNC(inarray)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>inarray(&lt;array variable&gt;,&lt;value&gt;)</summary>
public sealed class Inarray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["inarray"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "buildin_inarray: not a variable");
            return false;
        }
        var name = st.RefName(data);
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_inarray")) return false;
        var isString = ScriptVm.IsStringVariable(name);
        var size = st.Vm.StoreOf(st, name, data.Ref)?.HighestKey(data.RefId, isString) ?? 0;
        if (size == 0)
        {
            st.PushInt(-1);
            return true;
        }
        if (size >= Arrays.MaxSize)
        {
            st.Vm.Fail(st, "buildin_inarray: The array is too large.");
            return false;
        }
        var id = data.RefId;
        if (isString)
        {
            var value = st.GetStr(3);
            for (uint i = 0; i < size; ++i)
                if (st.Vm.GetVal2Str(st, RegDb.Uid(id, i), data.Ref).AsSpan().SequenceEqual(value))
                {
                    st.PushInt((int)i);
                    return true;
                }
        }
        else
        {
            var value = st.GetNum64(3);
            for (uint i = 0; i < size; ++i)
                if (st.Vm.GetVal2Num(st, RegDb.Uid(id, i), data.Ref) == value)
                {
                    st.PushInt((int)i);
                    return true;
                }
        }
        st.PushInt(-1);
        return true;
    }
}
