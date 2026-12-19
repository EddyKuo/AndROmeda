// Ported from rathena src/map/script.cpp:21211-21268 (BUILDIN_FUNC(waitingroom2bg)) (commit 1c33058), GPL-3.0.
// Game API Battleground.FromWaitingRoom; the members go to $@arenamembers[] and $@arenamembersnum.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>waitingroom2bg("&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,"&lt;On Quit Event&gt;","&lt;On Death Event&gt;"{,"&lt;NPC Name&gt;"}}) -&gt; &lt;bg id&gt;</summary>
public sealed class Waitingroom2bg : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["waitingroom2bg"];

    internal static readonly byte[] MembersVar = CType.Bytes("$@arenamembers");
    private static readonly byte[] NumVar = CType.Bytes("$@arenamembersnum");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = st.HasData(7) ? NpcCommand.NpcByName(st, h, st.GetLatin1(7)) : st.Oid;
        var map = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var quit = "";
        var death = "";
        if (st.HasData(5)) { quit = st.GetLatin1(5); Donpcevent.CheckEvent(st, quit); } // Logout Event
        if (st.HasData(6)) { death = st.GetLatin1(6); Donpcevent.CheckEvent(st, death); } // Die Event
        if (nd == 0 || h.Api!.Battleground.FromWaitingRoom(NpcCommand.Ctx(st), nd, map, x, y, quit, death) is not { Ok: true, Value: { BgId: > 0 } team })
        {
            st.PushInt(0);
            return true;
        }
        var vm = st.Vm;
        var id = vm.Env.Str.Add(MembersVar);
        for (var c = 0; c < team.Joined.Count; c++) vm.SetRegNum(st, 0, RegDb.Uid(id, (uint)c), MembersVar, team.Joined[c], null);
        vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(NumVar), 0), NumVar, team.Joined.Count, null);
        st.PushInt(team.BgId);
        return true;
    }
}
