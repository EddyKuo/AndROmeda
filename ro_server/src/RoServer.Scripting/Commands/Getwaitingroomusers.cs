// Ported from rathena src/map/script.cpp:13141-13165 (BUILDIN_FUNC(getwaitingroomusers)) (commit 1c33058), GPL-3.0.
// The users' account ids go to .@waitingroom_users[] and .@waitingroom_usercount (setd_sub_num).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getwaitingroomusers {"&lt;npc_name&gt;"};</summary>
public sealed class Getwaitingroomusers : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getwaitingroomusers"];

    private static readonly byte[] UsersVar = CType.Bytes(".@waitingroom_users"), CountVar = CType.Bytes(".@waitingroom_usercount");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = Delwaitingroom.NpcArg(st, h, 2);
        if (nd == 0 || h.Api!.WaitingRoom.Users(NpcCommand.Ctx(st), nd) is not { Ok: true, Value: { } users }) return true;
        var vm = st.Vm;
        var id = vm.Env.Str.Add(UsersVar);
        for (var j = 0; j < users.Count; j++) vm.SetRegNum(st, 0, RegDb.Uid(id, (uint)j), UsersVar, users[j], null);
        vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(CountVar), 0), CountVar, users.Count, null);
        return true;
    }
}
