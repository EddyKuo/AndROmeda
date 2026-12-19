// Ported from rathena src/map/script.cpp:21270-21321 (BUILDIN_FUNC(waitingroom2bg_single)) (commit 1c33058), GPL-3.0.
// Game API Battleground.JoinFirstWaiting.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>waitingroom2bg_single(&lt;battle group&gt;,{"&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,}"&lt;npc name&gt;") -&gt; &lt;bool&gt;</summary>
public sealed class Waitingroom2bg_single : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["waitingroom2bg_single"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var bgId = st.GetNum(2);
        string? map = null;
        int x = 0, y = 0;
        if (st.HasData(3))
        {
            map = st.GetLatin1(3);
            x = st.GetNum(4);
            y = st.GetNum(5);
        }
        var nd = NpcCommand.NpcByName(st, h, st.GetLatin1(6));
        var r = h.Api!.Battleground.JoinFirstWaiting(NpcCommand.Ctx(st), bgId, nd, map, x, y);
        if (r.Code == ResultCode.InvalidArgument)
        {
            h.Log($"buildin_waitingroom2bg_single: Map {map ?? "(respawn)"} requires the mapflag MF_BATTLEGROUND.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
