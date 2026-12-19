// Ported from rathena src/map/script.cpp:13106-13121 (BUILDIN_FUNC(delwaitingroom)) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.Delete (chat_deletenpcchat).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>delwaitingroom {"&lt;npc_name&gt;"};</summary>
public sealed class Delwaitingroom : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["delwaitingroom"];

    /// <summary>The NPC named by the argument at loc (npc_name2id), else the script's NPC; 0 when none.</summary>
    internal static int NpcArg(ScriptState st, INpcScriptHost h, int loc) =>
        st.HasData(loc) ? NpcCommand.NpcByName(st, h, CType.Latin1(st.GetStr(loc))) : st.Oid;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var nd = NpcArg(st, h, 2);
        if (nd != 0) h.Api!.WaitingRoom.Delete(NpcCommand.Ctx(st), nd);
        return true;
    }
}
