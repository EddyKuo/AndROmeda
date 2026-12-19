// Ported from rathena src/map/script.cpp:21535-21563 (BUILDIN_FUNC(bg_get_data)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Members; type 1 fills $@arenamembers[] and $@arenamemberscount.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_get_data(&lt;battle group&gt;,&lt;type&gt;) -&gt; type 0: the member count, 1: the member count with $@arenamembers[]</summary>
public sealed class Bg_get_data : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_get_data"];

    private static readonly byte[] CountVar = CType.Bytes("$@arenamemberscount");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var bgId = st.GetNum(2);
        var type = st.GetNum(3);
        if (h.Api!.Battleground.Members(NpcCommand.Ctx(st), bgId) is not { Ok: true, Value: { } members })
        {
            st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case 0:
                st.PushInt(members.Count);
                break;
            case 1:
            {
                var vm = st.Vm;
                var id = vm.Env.Str.Add(Waitingroom2bg.MembersVar);
                for (var i = 0; i < members.Count; i++) vm.SetRegNum(st, 0, RegDb.Uid(id, (uint)i), Waitingroom2bg.MembersVar, members[i], null);
                vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(CountVar), 0), CountVar, members.Count, null);
                st.PushInt(members.Count);
                break;
            }
            default:
                h.Log($"script:bg_get_data: unknown data identifier {type}"); // nothing pushed, as in rathena
                break;
        }
        return true;
    }
}
