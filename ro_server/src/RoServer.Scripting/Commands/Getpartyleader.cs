// Ported from rathena src/map/script.cpp:9045-9076 (BUILDIN_FUNC(getpartyleader)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// getpartyleader(&lt;party id&gt;{,&lt;type&gt;}): the leader's name (type 0), account id (1), char id (2), class (3),
/// map (4) or level (5); "null" / -1 without a party or leader.
/// </summary>
public sealed class Getpartyleader : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getpartyleader"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var partyId = st.GetNum(2);
        var type = st.GetOptNum(3);
        var leader = h.Api!.Social.Get(NpcCommand.Ctx(st), partyId) is { Ok: true, Value: { } p }
            ? p.Members.FirstOrDefault(m => m.Leader)
            : null;
        if (leader is null) // leader not found
        {
            if (type != 0) st.PushInt(-1);
            else st.PushConstStr("null"u8.ToArray());
            return true;
        }
        switch (type)
        {
            case 1: st.PushInt(leader.AccountId); break;
            case 2: st.PushInt(leader.CharId); break;
            case 3: st.PushInt(leader.Class); break;
            case 4: st.PushStr(Encoding.Latin1.GetBytes(leader.Map)); break;
            case 5: st.PushInt(leader.BaseLevel); break;
            default: st.PushStr(Encoding.Latin1.GetBytes(leader.Name)); break;
        }
        return true;
    }
}
