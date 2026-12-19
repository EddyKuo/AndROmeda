// Ported from rathena src/map/script.cpp:9188-9236 (BUILDIN_FUNC(strcharinfo)) (commit 1c33058), GPL-3.0.
// Parties are not readable through the Game API yet: type 1 returns "".
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>strcharinfo(&lt;type&gt;{,&lt;char_id&gt;})</summary>
public sealed class Strcharinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["strcharinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_strcharinfo", out var rid)
            || h.Api!.Player.Get(new CallContext(Caller.Npc(st.Oid), rid), rid) is not { Ok: true, Value: { } p })
        {
            st.PushConstStr([]);
            return false;
        }
        switch (st.GetNum(2))
        {
            case 0: st.PushStr(Encoding.Latin1.GetBytes(p.Name)); break;
            case 1: st.PushConstStr([]); break; // party name
            case 2: // guild name (sd->guild)
            {
                var ctx = new CallContext(Caller.Npc(st.Oid), rid);
                if (h.Api.Guild.IdOf(ctx, rid) is { Ok: true, Value: > 0 } gid && h.Api.Guild.Get(ctx, gid.Value) is { Ok: true, Value: { } g })
                    st.PushStr(Encoding.Latin1.GetBytes(g.Name));
                else
                    st.PushConstStr([]);
                break;
            }
            case 3: st.PushConstStr(Encoding.Latin1.GetBytes(p.Position.Map)); break;
            default:
                h.Log("buildin_strcharinfo: unknown parameter.");
                st.PushConstStr([]);
                break;
        }
        return true;
    }
}
