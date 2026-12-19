// Ported from rathena src/map/script.cpp:13225-13268 (BUILDIN_FUNC(getwaitingroomstate)) (commit 1c33058), GPL-3.0.
// Game API WaitingRoom.State.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getwaitingroomstate(&lt;type&gt;{,"&lt;npc_name&gt;"}) -&gt; &lt;info&gt;</summary>
public sealed class Getwaitingroomstate : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getwaitingroomstate"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var type = st.GetNum(2);
        var nd = Delwaitingroom.NpcArg(st, h, 3);
        if (nd == 0 || h.Api!.WaitingRoom.State(NpcCommand.Ctx(st), nd) is not { Ok: true, Value: { } cd })
        {
            st.PushInt(-1);
            return true;
        }
        switch (type)
        {
            case 0: st.PushInt(cd.Users); break;
            case 1: st.PushInt(cd.Limit); break;
            case 2: st.PushInt(cd.Trigger & 0x7f); break;
            case 3: st.PushInt((cd.Trigger & 0x80) != 0 ? 1 : 0); break;
            case 4: st.PushStr(cd.Title); break;
            case 5: st.PushStr(cd.Password); break;
            case 16: st.PushStr(Encoding.Latin1.GetBytes(cd.Event)); break;
            case 32: st.PushInt(cd.Users >= cd.Limit ? 1 : 0); break;
            case 33: st.PushInt(cd.Users >= cd.Trigger ? 1 : 0); break;
            default: st.PushInt(-1); break;
        }
        return true;
    }
}
