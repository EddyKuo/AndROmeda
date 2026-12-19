// Ported from rathena src/map/script.cpp:13943-13948 (BUILDIN_FUNC(agitstart3)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitstart3;: starts WoE Third Edition (OnAgitStart3).</summary>
public sealed class Agitstart3 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitstart3"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitStart(NpcCommand.Ctx(st), 3); // guild_agit3_start
        return true;
    }
}
