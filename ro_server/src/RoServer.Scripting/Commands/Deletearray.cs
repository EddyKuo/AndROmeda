// Ported from rathena src/map/script.cpp:6518-6629 (BUILDIN_FUNC(deletearray)) (commit 1c33058), GPL-3.0.
// rathena picks between walking the indexes and walking the array's key list for speed; both give the same result,
// this walks the key list (sorted) every time.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>deletearray &lt;array name&gt;[&lt;first value&gt;]{,&lt;amount of entries to delete&gt;};</summary>
public sealed class Deletearray : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["deletearray"];

    public bool Run(ScriptState st)
    {
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:deletearray: not a variable");
            return false; // not a variable
        }
        var id = data.RefId;
        var start = data.RefIndex;
        var name = st.RefName(data);
        if (Arrays.NeedsPlayer(name) && !st.Vm.Rid2Sd(st, "buildin_deletearray")) return true; // no player attached
        var src = st.Vm.StoreOf(st, name, data.Ref);
        if (src is null)
        {
            st.Vm.Fail(st, "script:deletearray: not a array");
            return false;
        }
        var isString = ScriptVm.IsStringVariable(name);
        src.EnsureZero(id, isString); // script_array_ensure_zero
        if (src.Size(id) == 0) return true; // non-existent array, nothing to empty
        var end = src.HighestKey(id, isString);
        if (start >= end) return true; // nothing to free

        var list = src.Entries().Where(e => RegDb.VarId(e.Uid) == id).Select(e => RegDb.VarIndex(e.Uid)).Distinct().Order().ToList();
        if (st.HasData(3))
        {
            var count = (uint)st.GetNum(3);
            if (count > end - start) count = end - start;
            if (count <= 0) return true; // nothing to free
            var i = 0;
            while (i < list.Count && list[i] < start) i++;
            for (; i < list.Count && list[i] < start + count; i++)
                st.Vm.ClearReg(st, 0, RegDb.Uid(id, list[i]), name, data.Ref); // clear any entries between start and start+count
            for (; i < list.Count && list[i] < end; i++)
            {
                // Move back count positions any entries between start+count to fill the gaps
                var from = RegDb.Uid(id, list[i]);
                var to = RegDb.Uid(id, list[i] - count);
                if (isString) st.Vm.SetRegStr(st, 0, to, name, st.Vm.GetVal2Str(st, from, data.Ref), data.Ref);
                else st.Vm.SetRegNum(st, 0, to, name, st.Vm.GetVal2Num(st, from, data.Ref), data.Ref);
                st.Vm.ClearReg(st, 0, from, name, data.Ref); // clear their originals
            }
        }
        else
        {
            foreach (var key in list)
                if (key >= start) st.Vm.ClearReg(st, 0, RegDb.Uid(id, key), name, data.Ref);
        }
        return true;
    }
}
