// Ported from rathena src/map/script.cpp:21355-21401 (BUILDIN_FUNC(bg_join)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Join.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_join(&lt;battle group&gt;,{"&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;char id&gt;}}) -&gt; &lt;bool&gt;</summary>
public sealed class Bg_join : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_join"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var api = h.Api!;
        var ctx = NpcCommand.Ctx(st);
        var bgId = st.GetNum(2);
        if (api.Battleground.Members(ctx, bgId) is not { Ok: true }) // no such team
        {
            st.PushInt(0);
            return true;
        }
        string? map = null;
        int x = 0, y = 0;
        if (st.HasData(3))
        {
            map = st.GetLatin1(3);
            if (!NpcCommand.MapExists(st, h, map)) { st.PushInt(0); return true; } // Invalid Map
            x = st.GetNum(4);
            y = st.GetNum(5);
        }
        if (!st.Vm.CharId2Sd(st, 6, "buildin_bg_join", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        var r = api.Battleground.Join(ctx, bgId, cid, map, x, y);
        if (r.Code == ResultCode.InvalidArgument)
        {
            h.Log($"buildin_bg_join: Map {map ?? "(respawn)"} requires the mapflag MF_BATTLEGROUND.");
            st.PushInt(0);
            return false;
        }
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
