// Ported from rathena src/map/script.cpp:6388-6479 (BUILDIN_FUNC(copyarray)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>copyarray &lt;destination array variable&gt;,&lt;source array variable&gt;,&lt;count&gt;;</summary>
public sealed class Copyarray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["copyarray"];

    public bool Run(ScriptState st)
    {
        var data1 = st.GetData(2);
        var data2 = st.GetData(3);
        if (!data1.IsReference || !data2.IsReference)
        {
            st.Vm.Fail(st, "script:copyarray: not a variable");
            return false;
        }
        int id1 = data1.RefId, id2 = data2.RefId;
        int idx1 = (int)data1.RefIndex, idx2 = (int)data2.RefIndex;
        var name1 = st.RefName(data1);
        var name2 = st.RefName(data2);
        var isString = ScriptVm.IsStringVariable(name1);
        if (isString != ScriptVm.IsStringVariable(name2))
        {
            st.Vm.Fail(st, "script:copyarray: type mismatch");
            return false;
        }
        if ((Arrays.NeedsPlayer(name1) || Arrays.NeedsPlayer(name2)) && !st.Vm.Rid2Sd(st, "buildin_copyarray")) return true;

        var count = (uint)st.GetNum(4);
        if (count > Arrays.MaxSize - (uint)idx1) count = Arrays.MaxSize - (uint)idx1;
        if (count <= 0 || (id1 == id2 && idx1 == idx2)) return true; // nothing to copy

        void Copy(int i)
        {
            var dst = RegDb.Uid(id1, (uint)(idx1 + i));
            var src = RegDb.Uid(id2, (uint)(idx2 + i));
            if (isString) st.Vm.SetRegStr(st, 0, dst, name1, st.Vm.GetVal2Str(st, src, data2.Ref), data1.Ref);
            else st.Vm.SetRegNum(st, 0, dst, name1, st.Vm.GetVal2Num(st, src, data2.Ref), data1.Ref);
        }

        if (id1 == id2 && idx1 > idx2)
        {
            // destination might be overlapping the source - copy in reverse order
            for (var i = (int)count - 1; i >= 0; --i) Copy(i);
        }
        else
        {
            // normal copy
            for (var i = 0; i < count; ++i)
            {
                if ((uint)(idx2 + i) < Arrays.MaxSize) Copy(i);
                else st.Vm.ClearReg(st, 0, RegDb.Uid(id1, (uint)(idx1 + i)), name1, data1.Ref); // out of range - assume ""/0
            }
        }
        return true;
    }
}
