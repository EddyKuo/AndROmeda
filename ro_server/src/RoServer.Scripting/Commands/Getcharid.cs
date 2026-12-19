// Ported from rathena src/map/script.cpp:8884-8909 (BUILDIN_FUNC(getcharid)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getcharid(&lt;type&gt;{,"&lt;character name&gt;"})</summary>
public sealed class Getcharid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getcharid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var num = st.GetNum(2);
        var cid = NpcCommand.Nick2Sd(st, h, 3);
        if (cid == 0 || h.Api!.Player.Get(NpcCommand.Ctx(st), cid) is not { Ok: true, Value: { } p })
        {
            st.PushInt(0); // return 0, according docs
            return true;
        }
        switch (num)
        {
            case 0: st.PushInt(p.CharId); break;
            case 1: st.PushInt(h.Api.Social.Of(NpcCommand.Ctx(st), cid) is { Ok: true } pt ? pt.Value : 0); break; // party_id
            case 2: st.PushInt(h.Api.Guild.IdOf(NpcCommand.Ctx(st), cid) is { Ok: true } g ? g.Value : 0); break; // guild_id
            case 3: st.PushInt(p.AccountId); break;
            case 4: st.PushInt(h.Api.Battleground.TeamOf(NpcCommand.Ctx(st), cid) is { Ok: true } bg ? bg.Value : 0); break; // bg_id
            case 5: st.PushInt(h.Api.Clan.Of(NpcCommand.Ctx(st) with { Subject = cid }) is { Ok: true } cl ? cl.Value : 0); break; // clan_id (live batch 43)
            default:
                h.Log($"buildin_getcharid: invalid parameter ({num}).");
                st.PushInt(0);
                break;
        }
        return true;
    }
}
