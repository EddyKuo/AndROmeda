// Ported from rathena src/map/script.cpp:16185-16230 (BUILDIN_FUNC(npctalk)) (commit 1c33058), GPL-3.0.
// The chat goes through Game API Npc.Talk (clif_messagecolor: ZC_NPC_CHAT, RGB to BGR there).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>npctalk("&lt;message&gt;"{,"&lt;NPC name&gt;"{,&lt;flag&gt;{,&lt;color&gt;}}});</summary>
public sealed class Npctalk : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npctalk"];

    // enum broadcast_flags (src/map/clif.hpp:244)
    private const int BcAll = 0, BcMap = 1, BcSelf = 3;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetStr(2);
        var color = 0xFFFFFF;
        int npcId;
        if (st.HasData(3) && st.GetStr(3).Length > 0)
            npcId = h.FindNpc(st.GetLatin1(3));
        else
            npcId = st.Oid;
        if (st.HasData(5)) color = st.GetNum(5);
        if (npcId == 0) return true;

        var target = NpcTalkTarget.Area;
        if (st.HasData(4))
            target = st.GetNum(4) switch
            {
                BcAll => NpcTalkTarget.All,
                BcMap => NpcTalkTarget.Map,
                BcSelf => NpcTalkTarget.Self,
                _ => NpcTalkTarget.Area,
            };
        var r = h.Api!.Npc.Talk(new CallContext(Caller.Npc(st.Oid), st.Rid), npcId, new TextBytes(str), target, color);
        return r.Ok;
    }
}
