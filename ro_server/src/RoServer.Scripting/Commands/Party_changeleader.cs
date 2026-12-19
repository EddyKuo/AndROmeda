// Ported from rathena src/map/script.cpp:23617-23651 (BUILDIN_FUNC(party_changeleader)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>party_changeleader &lt;party id&gt;,&lt;char id&gt;: 1 changed, 0 error, -1 no party, -2 not online, -3 not a member, -4 leads already.</summary>
public sealed class Party_changeleader : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_changeleader"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.Social.SetLeader(NpcCommand.Ctx(st), st.GetNum(2), st.GetNum(3));
        var v = r.Ok ? r.Value : 0;
        st.PushInt(v);
        return v >= 0;
    }
}
