// Ported from rathena src/map/script.cpp:17728-17803 (BUILDIN_FUNC(replacestr)) and 17810-17860 (countstr)
// (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>replacestr("&lt;input&gt;","&lt;search&gt;","&lt;replace&gt;"{,&lt;usecase&gt;{,&lt;count&gt;}}); countstr("&lt;input&gt;","&lt;search&gt;"{,&lt;usecase&gt;})</summary>
public sealed class Replacestr : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["replacestr", "countstr"];

    public bool Run(ScriptState st)
    {
        var input = st.GetStr(2);
        var find = st.GetStr(3);
        var count = st.FuncName == "countstr";
        if (find.Length == 0)
        {
            st.Vm.Fail(st, $"script:{st.FuncName}: Invalid search length.");
            return false;
        }
        var caseLoc = count ? 4 : 5;
        var usecase = true;
        if (st.HasData(caseLoc))
        {
            if (!st.IsInt(caseLoc))
            {
                st.Vm.Fail(st, $"script:{st.FuncName}: Invalid usecase value. Expected int32 got string");
                return false;
            }
            usecase = st.GetNum(caseLoc) != 0;
        }
        if (count)
        {
            var n = 0;
            for (var i = 0; i < input.Length; i++)
                if (Match(input, i, find, usecase)) { n++; i += find.Length - 1; }
            st.PushInt(n);
            return true;
        }

        var replace = st.GetStr(4);
        var limit = 0;
        if (st.HasData(6))
        {
            limit = st.GetNum(6);
            if (limit == 0)
            {
                st.Vm.Fail(st, "script:replacestr: Invalid count value. Expected int32 got string");
                return false;
            }
        }
        var output = new List<byte>(input.Length);
        var finds = 0;
        var k = 0;
        for (; k < input.Length; k++)
        {
            if (limit != 0 && limit == finds) break; // found enough, stop looking
            if (Match(input, k, find, usecase))
            {
                finds++;
                output.AddRange(replace);
                k += find.Length - 1;
            }
            else output.Add(input[k]);
        }
        if (k < input.Length) output.AddRange(input[k..]); // append excess after enough found
        st.PushStr([.. output]);
        return true;
    }

    // the inner loop of replacestr / countstr: input[i+f] past the end reads the NUL, which never matches
    private static bool Match(byte[] input, int i, byte[] find, bool usecase)
    {
        for (var f = 0; f < find.Length; f++)
        {
            var c = i + f < input.Length ? input[i + f] : (byte)0;
            if (c == find[f]) continue;
            if (usecase || CType.ToUpper(c) != CType.ToUpper(find[f])) return false;
        }
        return true;
    }
}
