// Ported from rathena src/map/script.cpp:13932-13937 (BUILDIN_FUNC(agitend2)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitend2;: ends WoE Second Edition (OnAgitEnd2).</summary>
public sealed class Agitend2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitend2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitEnd(NpcCommand.Ctx(st), 2); // guild_agit2_end
        return true;
    }
}
