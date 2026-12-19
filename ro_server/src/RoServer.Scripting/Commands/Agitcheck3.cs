// Ported from rathena src/map/script.cpp:13985-13989 (BUILDIN_FUNC(agitcheck3)) (commit 1c33058), GPL-3.0.
// guild_agit*: the flag and every NPC's event label run on the NPC event actor (Core/Social/GuildService.Castles.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>agitcheck3(): 1 while WoE Third Edition runs.</summary>
public sealed class Agitcheck3 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["agitcheck3"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        st.PushInt(h.Api!.Castle.AgitActive(NpcCommand.Ctx(st), 3) is { Ok: true, Value: true } ? 1 : 0); // agit3_flag
        return true;
    }
}
