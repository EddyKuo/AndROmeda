// Ported from rathena src/map/script.cpp:14421-14432 (BUILDIN_FUNC(wedding_effect), BUILDIN_DEF2 name "wedding")
// (commit 1c33058), GPL-3.0. clif_wedding_effect goes through Game API Family.WeddingEffect: around the attached
// player, or around the NPC when no player is attached.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>wedding;</summary>
public sealed class Wedding_effect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["wedding"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var attached = st.Rid != 0 && h.IsAttached(st.Rid);
        h.Api!.Family.WeddingEffect(new CallContext(Caller.Npc(st.Oid), attached ? st.Rid : 0), attached ? 0 : st.Oid);
        return true;
    }
}
