// Ported from rathena src/map/script.cpp:24287-24301 (BUILDIN_FUNC(clan_leave)) (commit 1c33058), GPL-3.0.
// clan_member_leave goes through Game API Clan.Leave.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>clan_leave({&lt;char id&gt;})</summary>
public sealed class Clan_leave : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["clan_leave"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_clan_leave", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        st.PushInt(h.Api!.Clan.Leave(new CallContext(Caller.Npc(st.Oid), cid)).Ok ? 1 : 0);
        return true;
    }
}
