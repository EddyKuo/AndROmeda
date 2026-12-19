// Ported from rathena src/map/script.cpp:13954-13959 (BUILDIN_FUNC(agitend3)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitend3;: ends WoE Third Edition (OnAgitEnd3).</summary>
public sealed class Agitend3 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitend3"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitEnd(NpcCommand.Ctx(st), 3); // guild_agit3_end
        return true;
    }
}
