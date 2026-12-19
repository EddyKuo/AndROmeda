// Ported from rathena src/map/script.cpp:13910-13915 (BUILDIN_FUNC(agitend)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitend;: ends WoE First Edition (OnAgitEnd).</summary>
public sealed class Agitend : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitend"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitEnd(NpcCommand.Ctx(st), 1); // guild_agit_end
        return true;
    }
}
