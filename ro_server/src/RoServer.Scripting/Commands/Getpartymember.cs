// Ported from rathena src/map/script.cpp:8972-9039 (BUILDIN_FUNC(getpartymember)) (commit 1c33058), GPL-3.0.
// The array argument is written like setd_sub_num / setd_sub_str (index j of the named variable).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// getpartymember(&lt;party id&gt;{,&lt;type&gt;{,&lt;array_variable&gt;}}): names (type 0), char ids (1) or account ids (2)
/// of the members into $@partymembername$ / $@partymembercid / $@partymemberaid or the given array;
/// $@partymembercount and the return value are the count.
/// </summary>
public sealed class Getpartymember : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getpartymember"];

    private static readonly byte[] NameVar = CType.Bytes("$@partymembername$"), CidVar = CType.Bytes("$@partymembercid"),
        AidVar = CType.Bytes("$@partymemberaid"), CountVar = CType.Bytes("$@partymembercount");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var vm = st.Vm;
        var j = 0;
        if (h.Api!.Social.Get(NpcCommand.Ctx(st), st.GetNum(2)) is { Ok: true, Value: { } party })
        {
            var type = st.GetOptNum(3);
            byte[]? varName = null;
            RegDb? reference = null;
            var rid = 0;
            if (st.HasData(4))
            {
                var data = st.GetData(4);
                if (!data.IsReference)
                {
                    h.Log("buildin_getpartymember: Error in argument! Please give a variable to store values in.");
                    return false;
                }
                varName = vm.Env.Str.GetStr(data.RefId);
                reference = st.GetRef(4);
                if (type <= 0 && varName[^1] != '$')
                {
                    h.Log($"buildin_getpartymember: The array {CType.Latin1(varName)} is not string type.");
                    return false;
                }
                if (varName[0] is not ((byte)'$' or (byte)'.' or (byte)'\'')) // not_server_variable
                {
                    if (!vm.Rid2Sd(st, "buildin_getpartymember"))
                    {
                        h.Log($"buildin_getpartymember: Cannot use a player variable '{CType.Latin1(varName)}' if no player is attached.");
                        return false;
                    }
                    rid = st.Rid;
                }
            }
            var target = varName ?? (type switch { 2 => AidVar, 1 => CidVar, _ => NameVar });
            var id = vm.Env.Str.Add(target);
            foreach (var m in party.Members) // member[i].account_id != 0, slot order
            {
                var uid = RegDb.Uid(id, (uint)j);
                switch (type)
                {
                    case 2: vm.SetRegNum(st, rid, uid, target, m.AccountId, reference); break;
                    case 1: vm.SetRegNum(st, rid, uid, target, m.CharId, reference); break;
                    default: vm.SetRegStr(st, rid, uid, target, Encoding.Latin1.GetBytes(m.Name), reference); break;
                }
                j++;
            }
        }
        vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(CountVar), 0), CountVar, j, null);
        st.PushInt(j);
        return true;
    }
}
