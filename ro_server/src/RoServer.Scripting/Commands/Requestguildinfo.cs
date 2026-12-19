// Ported from rathena src/map/script.cpp:14095-14108 (BUILDIN_FUNC(requestguildinfo)) (commit 1c33058), GPL-3.0.
// Game API Guild.RequestInfo (guild_npc_request_info).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>requestguildinfo &lt;guild id&gt;{,"&lt;event label&gt;"};</summary>
public sealed class Requestguildinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["requestguildinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var guildId = st.GetNum(2);
        var ev = "";
        if (st.HasData(3))
        {
            ev = st.GetLatin1(3);
            Donpcevent.CheckEvent(st, ev);
        }
        if (guildId > 0) h.Api!.Guild.RequestInfo(NpcCommand.Ctx(st), guildId, ev);
        return true;
    }
}
