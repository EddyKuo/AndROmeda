// Ported from rathena src/map/script.cpp:13991-14018 (BUILDIN_FUNC(flagemblem)) (commit 1c33058), GPL-3.0.
// nd->u.scr.guild_id, clif_guild_emblem_area and the guild_flags cache: Game API Castle.FlagEmblem.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>flagemblem &lt;guild id&gt;: the running NPC shows the guild's emblem.</summary>
public sealed class Flagemblem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["flagemblem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var gid = st.GetNum(2);
        if (gid < 0) return true;
        var r = h.Api!.Castle.FlagEmblem(NpcCommand.Ctx(st), st.Oid, gid);
        if (r.Code == ResultCode.NotFound) h.Log($"script:flagemblem: npc {st.Oid} not found");
        else if (r.Code == ResultCode.InvalidArgument) h.Log($"script:flagemblem: unexpected subtype for npc {st.Oid}");
        return true; // SCRIPT_CMD_SUCCESS in every case
    }
}
