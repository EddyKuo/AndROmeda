// Ported from rathena src/map/script.cpp:17267-17322 (BUILDIN_FUNC(explode)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>explode(&lt;dest_string_array&gt;,&lt;string&gt;,&lt;delimiter&gt;): splits at the delimiter's first character.</summary>
public sealed class Explode : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["explode"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        var str = st.GetStr(3);
        var delimStr = st.GetStr(4);
        var delimiter = delimStr.Length > 0 ? delimStr[0] : (byte)0; // '\0' never matches inside a C string
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:explode: not a variable");
            return false; // not a variable
        }
        var id = data.RefId;
        var start = data.RefIndex;
        var name = st.RefName(data);
        if (!ScriptVm.IsStringVariable(name))
        {
            st.Vm.Fail(st, "script:explode: not string array");
            return false; // data type mismatch
        }
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_explode")) return true; // no player attached

        var temp = new List<byte>(str.Length);
        foreach (var b in str)
        {
            if (b == delimiter && start < Arrays.MaxSize - 1)
            {
                // break at delimiter but ignore after reaching last array index
                st.Vm.SetRegStr(st, 0, Uid(id, start++), name, temp.ToArray(), data.Ref);
                temp.Clear();
            }
            else temp.Add(b);
        }
        // set last string
        st.Vm.SetRegStr(st, 0, Uid(id, start), name, temp.ToArray(), data.Ref);
        return true;
    }

    /// <summary>reference_uid(id, idx).</summary>
    internal static long Uid(int id, uint index) => (long)(((ulong)index << 32) | (uint)id);
}
