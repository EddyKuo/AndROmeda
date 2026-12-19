// Ported from rathena src/map/script.cpp:14311-14360 (BUILDIN_FUNC(mapwarp)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>mapwarp "&lt;from map&gt;","&lt;to map&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;type&gt;,&lt;ID for type&gt;}: type 0 everyone, 1 guild, 2 party.</summary>
public sealed class Mapwarp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mapwarp"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var str = st.GetLatin1(3);
        var x = st.GetNum(4);
        var y = st.GetNum(5);
        int checkVal = 0, checkId = 0;
        if (st.HasData(7))
        {
            checkVal = st.GetNum(6);
            checkId = st.GetNum(7);
        }
        h.Api!.Movement.MapWarp(NpcCommand.Ctx(st), mapname, str, x, y, checkVal, checkId); // unknown maps: nothing
        return true;
    }
}
