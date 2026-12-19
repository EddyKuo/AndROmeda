// Ported from rathena src/map/script.cpp:13921-13926 (BUILDIN_FUNC(agitstart2)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitstart2;: starts WoE Second Edition (OnAgitStart2).</summary>
public sealed class Agitstart2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitstart2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitStart(NpcCommand.Ctx(st), 2); // guild_agit2_start
        return true;
    }
}
