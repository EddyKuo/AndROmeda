// Ported from rathena src/map/script.cpp:12048-12072 (BUILDIN_FUNC(areaannounce)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>areaannounce "&lt;map name&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;,"&lt;text&gt;",&lt;flag&gt;{,&lt;fontColor&gt;{,&lt;fontType&gt;{,&lt;fontSize&gt;{,&lt;fontAlign&gt;{,&lt;fontY&gt;}}}}};</summary>
public sealed class Areaannounce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["areaannounce"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        int x0 = st.GetNum(3), y0 = st.GetNum(4), x1 = st.GetNum(5), y1 = st.GetNum(6);
        var message = Announce.Message(st, st.GetStr(7), st.GetNum(8), 9);
        h.Api!.Broadcast.AreaAnnounce(NpcCommand.Ctx(st), mapname, x0, y0, x1, y1, message);
        return true;
    }
}
