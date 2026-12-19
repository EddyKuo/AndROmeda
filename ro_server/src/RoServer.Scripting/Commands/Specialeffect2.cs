// Ported from rathena src/map/script.cpp:15634-15651 (BUILDIN_FUNC(specialeffect2)) (commit 1c33058), GPL-3.0.
// The effect plays on the player (clif_specialeffect(sd, ...)); see Specialeffect.cs for the targets.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>specialeffect2 &lt;effect number&gt;{,&lt;send_target&gt;{,"&lt;Player Name&gt;"}};</summary>
public sealed class Specialeffect2 : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["specialeffect2"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var cid = NpcCommand.Nick2Sd(st, h, 4);
        if (cid == 0) return true;
        var type = st.GetNum(2);
        var target = st.GetOptNum(3, 2);
        if (type <= Specialeffect.EfNone)
        {
            h.Log($"buildin_specialeffect2: unsupported effect id {type}");
            return false;
        }
        var ctx = new CallContext(Caller.Npc(st.Oid), cid);
        if (h.Api!.Player.Get(ctx, cid) is not { Ok: true, Value: { } p }) return true;
        h.Api.Npc.Effect(ctx, p.AccountId, type, Specialeffect.Target(target));
        return true;
    }
}
