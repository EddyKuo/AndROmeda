// Ported from rathena src/map/script.cpp:17328-17407 (BUILDIN_FUNC(implode)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>implode(&lt;string_array&gt;{,&lt;glue&gt;}): members 0..highest joined; "NULL" for an empty array.</summary>
public sealed class Implode : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["implode"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:implode: not a variable");
            return false; // not a variable
        }
        var id = data.RefId;
        var name = st.RefName(data);
        if (!ScriptVm.IsStringVariable(name))
        {
            st.Vm.Fail(st, "script:implode: not string array");
            return false; // data type mismatch
        }
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_implode")) return true; // no player attached

        var db = st.Vm.StoreOf(st, name, data.Ref);
        var arraySize = db?.HighestKey(id, true) ?? 0;
        if (arraySize == 0)
        {
            st.Vm.Host.Log("script:implode: array length = 0");
            st.PushStr(Encoding.Latin1.GetBytes("NULL"));
            return true;
        }
        var glue = st.HasData(3) ? st.GetStr(3) : [];
        var output = new List<byte>();
        for (uint i = 0; i < arraySize; i++)
        {
            output.AddRange(st.Vm.GetVal2Str(st, Explode.Uid(id, i), data.Ref));
            if (i < arraySize - 1) output.AddRange(glue);
        }
        st.PushStr([.. output]);
        return true;
    }
}
