// Ported from rathena src/map/script.cpp:13270-13325 (BUILDIN_FUNC(warpwaitingpc)) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.WarpUsers; the ids go to $@warpwaitingpc[] and the count to $@warpwaitingpcnum.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>warpwaitingpc "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;number of players&gt;};</summary>
public sealed class Warpwaitingpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["warpwaitingpc"];

    private static readonly byte[] IdsVar = CType.Bytes("$@warpwaitingpc"), NumVar = CType.Bytes("$@warpwaitingpcnum");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Oid == 0) return true;
        var map = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        int? n = st.HasData(5) ? st.GetNum(5) : null;
        if (h.Api!.WaitingRoom.WarpUsers(NpcCommand.Ctx(st), st.Oid, map, x, y, n) is not { Ok: true, Value: { } ids }) return true;
        var vm = st.Vm;
        var id = vm.Env.Str.Add(IdsVar);
        for (var i = 0; i < ids.Count; i++) vm.SetRegNum(st, 0, RegDb.Uid(id, (uint)i), IdsVar, ids[i], null);
        vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(NumVar), 0), NumVar, ids.Count, null);
        return true;
    }
}
