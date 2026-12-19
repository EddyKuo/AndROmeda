// Ported from rathena src/map/script.cpp:23496-23533 (BUILDIN_FUNC(party_create)) and party.cpp party_created
// 186-190 ($@party_create_id) (commit 1c33058), GPL-3.0.
// As in rathena the party is made after the command returns (the char server's answer); $@party_create_id is set
// here only when the creation finished at once.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// party_create("&lt;party name&gt;"{,&lt;char id&gt;{,&lt;item share&gt;{,&lt;item share type&gt;}}}): 1 requested,
/// -1 player not found, -2 already in a party, -3 the name exists, 0 empty name.
/// </summary>
public sealed class Party_create : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["party_create"];

    private static readonly byte[] IdVar = CType.Bytes("$@party_create_id");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_party_create", out var cid))
        {
            st.PushInt(-1);
            return false;
        }
        var ctx = new CallContext(Caller.Npc(st.Oid), cid);
        var api = h.Api!.Social;
        if (api.Of(ctx, cid) is { Ok: true, Value: > 0 })
        {
            st.PushInt(-2);
            return false;
        }
        var raw = st.GetLatin1(2);
        var name = (raw.Length > 23 ? raw[..23] : raw).Trim(' ', '\t', '\n', '\r', '\f', '\v'); // safestrncpy + trim
        if (api.Find(ctx, name).Ok)
        {
            st.PushInt(-3);
            return false;
        }
        var item1 = st.HasData(4) && st.GetNum(4) != 0;
        var item2 = st.HasData(5) && st.GetNum(5) != 0;
        if (name.Length == 0)
        {
            st.PushInt(0); // party_create: empty name
            return true;
        }
        var task = api.Create(ctx, name, item1, item2);
        if (task.IsCompletedSuccessfully && task.Result is { Ok: true } r)
            st.Vm.SetRegNum(st, 0, RegDb.Uid(st.Vm.Env.Str.Add(IdVar), 0), IdVar, r.Value, null);
        st.PushInt(1);
        return true;
    }
}
