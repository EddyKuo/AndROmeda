// Ported from rathena src/map/script.cpp:23591-23605 (BUILDIN_FUNC(party_delmember)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// party_delmember {&lt;char id&gt;,&lt;party id&gt;}: without arguments the attached player leaves its party; an
/// online char id leaves its own party; otherwise the char id is removed from the party id.
/// </summary>
public sealed class Party_delmember : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_delmember"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var api = h.Api!;
        var ctx = NpcCommand.Ctx(st);
        if (!st.HasData(2) && !st.HasData(3))
        {
            if (!st.Vm.Rid2Sd(st, "buildin_party_delmember"))
            {
                st.PushInt(-1);
                return false;
            }
            st.PushInt(api.Social.RemoveMember(ctx, st.Rid, 0) is { Ok: true } a ? a.Value : 0);
            return true;
        }
        // script_charid2sd(2, sd) finds the online one; the core does the same lookup for the char id
        var charId = st.GetOptNum(2, st.Rid);
        var partyId = st.GetOptNum(3);
        st.PushInt(api.Social.RemoveMember(ctx, charId, partyId) is { Ok: true } r ? r.Value : 0);
        return true;
    }
}
