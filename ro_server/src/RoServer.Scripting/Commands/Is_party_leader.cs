// Ported from rathena src/map/script.cpp:26522-26547 (BUILDIN_FUNC(is_party_leader)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>is_party_leader({&lt;party id&gt;}): the attached player leads the party (default: their own).</summary>
public sealed class Is_party_leader : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["is_party_leader"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_is_party_leader"))
        {
            st.PushInt(0);
            return false;
        }
        var partyId = st.GetOptNum(2); // 0: sd->status.party_id
        st.PushInt(h.Api!.Social.IsLeader(NpcCommand.Ctx(st), partyId) is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
