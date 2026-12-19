// Ported from rathena src/map/script.cpp:13187-13223 (BUILDIN_FUNC(enablewaitingroomevent), BUILDIN_FUNC(disablewaitingroomevent)) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.SetEvent (chat_enableevent / chat_disableevent).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>enablewaitingroomevent {"&lt;npc_name&gt;"}; and disablewaitingroomevent {"&lt;npc_name&gt;"};</summary>
public sealed class Enablewaitingroomevent : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["enablewaitingroomevent", "disablewaitingroomevent"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = Delwaitingroom.NpcArg(st, h, 2);
        if (nd != 0) h.Api!.WaitingRoom.SetEvent(NpcCommand.Ctx(st), nd, st.FuncName == "enablewaitingroomevent");
        return true;
    }
}
