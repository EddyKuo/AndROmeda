// Ported from rathena src/map/script.cpp:13167-13185 (BUILDIN_FUNC(waitingroomkickall), BUILDIN_DEF2 kickwaitingroomall) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.KickAll (chat_npckickall).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>kickwaitingroomall {"&lt;npc_name&gt;"};</summary>
public sealed class Kickwaitingroomall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["kickwaitingroomall"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = Delwaitingroom.NpcArg(st, h, 2);
        if (nd != 0) h.Api!.WaitingRoom.KickAll(NpcCommand.Ctx(st), nd);
        return true;
    }
}
