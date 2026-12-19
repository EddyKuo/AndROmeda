// Ported from rathena src/map/script.cpp:23659-23668 (BUILDIN_FUNC(party_changeoption)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>party_changeoption &lt;party id&gt;,&lt;option&gt;,&lt;flag&gt;: 1 done, 0 invalid option, -1 no party.</summary>
public sealed class Party_changeoption : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_changeoption"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.Social.ChangeOption(NpcCommand.Ctx(st), st.GetNum(2), st.GetNum(3), st.GetNum(4));
        var v = r.Ok ? r.Value : 0;
        st.PushInt(v);
        return v >= 0;
    }
}
