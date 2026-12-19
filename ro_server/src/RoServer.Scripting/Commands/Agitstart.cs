// Ported from rathena src/map/script.cpp:13899-13904 (BUILDIN_FUNC(agitstart)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitstart;: starts WoE First Edition (OnAgitStart).</summary>
public sealed class Agitstart : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitstart"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        h.Api!.Castle.AgitStart(NpcCommand.Ctx(st), 1); // guild_agit_start
        return true;
    }
}
