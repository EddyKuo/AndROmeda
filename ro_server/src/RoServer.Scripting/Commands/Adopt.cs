// Ported from rathena src/map/script.cpp:24528-24581 (BUILDIN_FUNC(adopt)) (commit 1c33058), GPL-3.0.
// The parent and baby (name or char id) are looked up with Game API Player.GetByName / Player.Get; pc_try_adopt and
// clif_Adopt_request go through Family.Adopt. Pushes the e_adopt_responses value.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>adopt("&lt;parent name&gt;"|&lt;parent char id&gt;,"&lt;baby name&gt;"|&lt;baby char id&gt;)</summary>
public sealed class Adopt : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["adopt"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var ctx = new CallContext(Caller.Npc(st.Oid));
        int Find(int loc, string what)
        {
            if (st.IsString(loc))
            {
                var name = CType.Latin1(st.GetStr(loc));
                if (h.Api!.Player.GetByName(ctx, name) is { Ok: true } p) return p.Value!.CharId;
                h.Log($"buildin_adopt: Non-existant {what} character {name} requested.");
                return 0;
            }
            var cid = st.GetNum(loc);
            if (h.Api!.Player.Get(ctx, cid) is { Ok: true }) return cid;
            h.Log($"buildin_adopt: Non-existant {what} character {cid} requested.");
            return 0;
        }
        var parent = Find(2, "parent");
        if (parent == 0) return false;
        var baby = Find(3, "baby");
        if (baby == 0) return false;
        var r = h.Api!.Family.Adopt(ctx, parent, baby);
        var response = r.Ok ? r.Value : 5; // ADOPT_CHARACTER_NOT_FOUND
        st.PushInt(response);
        return response == 0;
    }
}
