// Ported from rathena src/map/script.cpp:13975-13979 (BUILDIN_FUNC(agitcheck2)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitcheck2(): 1 while WoE Second Edition runs.</summary>
public sealed class Agitcheck2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitcheck2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        st.PushInt(h.Api!.Castle.AgitActive(NpcCommand.Ctx(st), 2) is { Ok: true, Value: true } ? 1 : 0); // agit2_flag
        return true;
    }
}
