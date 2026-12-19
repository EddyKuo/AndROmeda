// Ported from rathena src/map/script.cpp:27510-27519 (BUILDIN_FUNC(getfame)) (commit 1c33058), GPL-3.0.
// sd->status.fame is Game API Player.ReadParam with SP_FAME (59, src/map/map.hpp:506).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getfame({&lt;char id&gt;}): the player's fame points.</summary>
public sealed class Getfame : IScriptCommand
{
    private const int SpFame = 59;

    public IReadOnlyList<string> Names { get; } = ["getfame"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_getfame", out var cid)) return false;
        var r = h.Api!.Player.ReadParam(new CallContext(Caller.Npc(st.Oid), cid), cid, SpFame);
        st.PushInt(r.Ok ? (int)r.Value : 0);
        return true;
    }
}
