// Ported from rathena src/map/script.cpp:24592-24680 (BUILDIN_FUNC(minmax)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>min(&lt;value&gt;,...) / max(&lt;value&gt;,...) and minimum / maximum</summary>
public sealed class Minmax : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["min", "minimum", "max", "maximum"];

    public bool Run(ScriptState st)
    {
        var i = 2;
        if (!st.HasData(i))
        {
            st.Vm.Fail(st, $"buildin_{st.FuncName}: no arguments given!");
            return false;
        }
        var isMin = st.FuncName.StartsWith("min", StringComparison.OrdinalIgnoreCase);
        var value = isMin ? long.MaxValue : long.MinValue; // SCRIPT_INT_MAX / SCRIPT_INT_MIN (int64)
        long Func(long a, long b) => isMin ? Math.Min(a, b) : Math.Max(a, b);
        for (; st.HasData(i); i++)
        {
            var data = st.GetData(i);
            if (data.IsInt)
            {
                value = Func(value, st.GetNum(i)); // script_getnum: int32
            }
            else if (data.IsReference)
            {
                // an array variable: every value from the given index up to the highest key
                var name = st.RefName(data);
                if (ScriptVm.IsStringVariable(name))
                {
                    st.Vm.Fail(st, $"buildin_{st.FuncName}: illegal type, need integer!");
                    return false;
                }
                if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_" + st.FuncName))
                {
                    st.Vm.Host.Log($"buildin_{st.FuncName}: Cannot use a player variable '{CType.Latin1(name)}' if no player is attached.");
                    return false;
                }
                var db = st.Vm.StoreOf(st, name, data.Ref);
                if (db is null)
                {
                    st.Vm.Fail(st, $"buildin_{st.FuncName}: not a array!");
                    return false;
                }
                var start = data.RefIndex;
                var end = db.HighestKey(data.RefId, false);
                if (start < end)
                    for (; start < end; start++)
                        value = Func(value, st.Vm.GetVal2Num(st, RegDb.Uid(data.RefId, start), data.Ref));
                else value = Func(value, 0);
            }
            else
            {
                st.Vm.Fail(st, $"buildin_{st.FuncName}: {(data.IsString ? "illegal type, need integer" : "not a supported data type")}!");
                return false;
            }
        }
        st.PushInt(value);
        return true;
    }
}
