// Ported from rathena src/map/script.cpp:13814-13836 (BUILDIN_FUNC(emotion)) (commit 1c33058), GPL-3.0.
// clif_emotion goes through Game API Npc.Emotion; the target is a game id (an NPC or a player's account id).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>emotion &lt;emotion ID&gt;{,&lt;target ID&gt;};</summary>
public sealed class Emotion : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["emotion"];

    /// <summary>ET_SURPRISE and ET_MAX (src/map/clif.hpp:263-353).</summary>
    public const int EtSurprise = 0, EtMax = 88;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var type = st.GetNum(2);
        if (type < EtSurprise || type >= EtMax)
        {
            h.Log($"buildin_emotion: Unknown emotion {type} (min={EtSurprise}, max={EtMax - 1}).");
            return false;
        }
        var target = st.GetOptNum(3, st.Oid);
        var r = h.Api!.Npc.Emotion(new CallContext(Caller.Npc(st.Oid), st.Rid), target, type);
        if (!r.Ok)
        {
            h.Log($"buildin_emotion: Unknown game ID supplied {target}.");
            return false;
        }
        return true;
    }
}
