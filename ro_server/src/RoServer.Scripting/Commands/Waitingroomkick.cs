// Ported from rathena src/map/script.cpp:13123-13139 (BUILDIN_FUNC(waitingroomkick)) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.Kick (chat_npckickchat).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>waitingroomkick "&lt;npc_name&gt;","&lt;kickusername&gt;";</summary>
public sealed class Waitingroomkick : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["waitingroomkick"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = NpcCommand.NpcByName(st, h, st.GetLatin1(2));
        var name = st.GetStr(3);
        if (nd != 0) h.Api!.WaitingRoom.Kick(NpcCommand.Ctx(st), nd, name);
        return true;
    }
}
