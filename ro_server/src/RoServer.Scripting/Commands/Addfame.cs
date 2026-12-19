// Ported from rathena src/map/script.cpp:27497-27507 (BUILDIN_FUNC(addfame)) (commit 1c33058), GPL-3.0.
// pc_addfame goes through Game API Player.AddFame (Core/Social/Fame.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>addfame(&lt;amount&gt;{,&lt;char id&gt;}): adds fame points; fails for a class without a fame list.</summary>
public sealed class Addfame : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["addfame"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_addfame", out var cid)) return false;
        return h.Api!.Player.AddFame(new CallContext(Caller.Npc(st.Oid), cid), st.GetNum(2)).Ok;
    }
}
