// Ported from rathena src/map/script.cpp:5737-5765 (buildin_areapercentheal_sub, BUILDIN_FUNC(areapercentheal)) (commit 1c33058), GPL-3.0.
// Game API Status.AreaPercentHeal (pc_percentheal for every player in the area).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>areapercentheal "&lt;map name&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;,&lt;hp&gt;,&lt;sp&gt;;</summary>
public sealed class Areapercentheal : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["areapercentheal"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        int x0 = st.GetNum(3), y0 = st.GetNum(4), x1 = st.GetNum(5), y1 = st.GetNum(6);
        int hp = st.GetNum(7), sp = st.GetNum(8);
        var r = h.Api!.Status.AreaPercentHeal(NpcCommand.Ctx(st), mapname, x0, y0, x1, y1, hp, sp);
        return r.Code != ResultCode.NotFound; // map_mapname2mapid < 0: SCRIPT_CMD_FAILURE
    }
}
