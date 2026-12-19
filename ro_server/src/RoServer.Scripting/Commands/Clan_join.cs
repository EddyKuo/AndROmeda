// Ported from rathena src/map/script.cpp:24270-24285 (BUILDIN_FUNC(clan_join)) (commit 1c33058), GPL-3.0.
// clan_member_join goes through Game API Clan.Join.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>clan_join(&lt;clan id&gt;{,&lt;char id&gt;})</summary>
public sealed class Clan_join : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["clan_join"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var clanId = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_clan_join", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        st.PushInt(h.Api!.Clan.Join(new CallContext(Caller.Npc(st.Oid), cid), clanId).Ok ? 1 : 0);
        return true;
    }
}
