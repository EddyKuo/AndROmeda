// Ported from rathena src/map/script.cpp:23675-23701 (BUILDIN_FUNC(party_destroy)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>party_destroy &lt;party id&gt;: 1 destroyed, 0 no such party or the leader could not leave.</summary>
public sealed class Party_destroy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_destroy"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var partyId = st.GetNum(2);
        if (!h.Api!.Social.Get(NpcCommand.Ctx(st), partyId).Ok)
        {
            st.PushInt(0);
            return false;
        }
        st.PushInt(h.Api.Social.Destroy(NpcCommand.Ctx(st), partyId) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
