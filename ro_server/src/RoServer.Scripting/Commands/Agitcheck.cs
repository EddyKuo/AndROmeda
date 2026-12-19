// Ported from rathena src/map/script.cpp:13965-13969 (BUILDIN_FUNC(agitcheck)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitcheck(): 1 while WoE First Edition runs.</summary>
public sealed class Agitcheck : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitcheck"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        st.PushInt(h.Api!.Castle.AgitActive(NpcCommand.Ctx(st), 1) is { Ok: true, Value: true } ? 1 : 0); // agit_flag
        return true;
    }
}
