// Ported from rathena src/map/script.cpp:23541-23578 (BUILDIN_FUNC(party_addmember)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>party_addmember &lt;party id&gt;,&lt;char id&gt;: 1 joined, 0 refused, -1 .. -5 as in rathena.</summary>
public sealed class Party_addmember : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_addmember"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.Social.AddMember(NpcCommand.Ctx(st), st.GetNum(2), st.GetNum(3));
        var v = r.Ok ? r.Value : 0;
        st.PushInt(v);
        return v >= 0; // the negative answers are SCRIPT_CMD_FAILURE
    }
}
